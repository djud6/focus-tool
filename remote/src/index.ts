/**
 * Remote state store.
 *
 * This Worker exists for one reason. On a machine its owner administers, a
 * countdown stored locally can be edited, and the owner of this tool is also its
 * author and knows exactly where that data lives. A server will not accept a
 * rewrite of the past. So the seven-day wait is measured here, on Cloudflare's
 * clock, from a creation time that nothing on the laptop can change.
 *
 * Deliberate properties, each load-bearing:
 *
 * - Server time is the only clock. No request ever carries a timestamp that is
 *   believed. Elapsed time is computed from when this server recorded the request.
 * - There is no update path. A creation time cannot be edited by any route.
 *   Submitting a different proposal replaces the request and restarts it, which
 *   only ever costs the requester time.
 * - Only a fingerprint is stored, never the rules. This server cannot tell what
 *   is blocked.
 * - History is append-only and lives here, off the machine, where the laptop
 *   cannot rewrite it.
 *
 * The honest ceiling: the local service could be patched to stop asking. That
 * leaves evidence, because this server's history would show no completed request
 * behind the change.
 */

export interface Env {
  DB: D1Database;
  /** Shared bearer secret, set with `wrangler secret put API_SECRET`. */
  API_SECRET?: string;
}

/** Seven days. One number, no variants. */
export const REQUIRED_SECONDS = 7 * 24 * 60 * 60;

const DEVICE_ID = /^[A-Za-z0-9-]{8,64}$/;
const FINGERPRINT = /^[0-9a-f]{64}$/;

type Clock = () => number;

interface StoredRequest {
  request_id: string;
  fingerprint: string;
  created_at: number;
}

export default {
  fetch(request: Request, env: Env): Promise<Response> {
    return handle(request, env, Date.now);
  },
} satisfies ExportedHandler<Env>;

/**
 * The whole Worker, with the clock injected.
 *
 * Production passes `Date.now`. Tests pass a controlled clock, which is what lets
 * them prove the exact seven-day boundary without depending on time mocking
 * inside the Workers runtime.
 */
export async function handle(request: Request, env: Env, now: Clock): Promise<Response> {
  if (!env.API_SECRET) {
    // Fail closed. An unconfigured store must not become an open one.
    return problem(503, "The store is not configured.");
  }

  if (!(await isAuthorised(request, env.API_SECRET))) {
    return problem(401, "Unauthorised.");
  }

  const url = new URL(request.url);
  const path = url.pathname.replace(/\/+$/, "");

  if (path === "/v1/time" && request.method === "GET") {
    return json(200, { utc: new Date(now()).toISOString() });
  }

  const match = path.match(/^\/v1\/devices\/([^/]+)\/(request|history)$/);
  if (!match) return problem(404, "Not found.");

  const [, deviceId, resource] = match;
  if (!DEVICE_ID.test(deviceId)) return problem(400, "Invalid device id.");

  if (resource === "history") {
    return request.method === "GET" ? history(env, deviceId) : problem(405, "Method not allowed.");
  }

  switch (request.method) {
    case "GET":
      return current(env, deviceId, now);
    case "PUT":
      return open(request, env, deviceId, now);
    case "DELETE":
      return close(url, env, deviceId, now);
    default:
      return problem(405, "Method not allowed.");
  }
}

async function current(env: Env, deviceId: string, now: Clock): Promise<Response> {
  const stored = await load(env, deviceId);
  return stored ? json(200, view(stored, now)) : problem(404, "No pending request.");
}

/**
 * Opens a request, keeps an identical one, or replaces a different one.
 *
 * Resubmitting the same fingerprint must not restart the wait, or simply opening
 * the edit screen again would cost days. Submitting a different one must restart
 * it, or a request could be nudged toward something more appealing while the
 * clock kept running.
 */
async function open(request: Request, env: Env, deviceId: string, now: Clock): Promise<Response> {
  let body: unknown;
  try {
    body = await request.json();
  } catch {
    return problem(400, "Body must be JSON.");
  }

  const fingerprint = (body as { fingerprint?: unknown })?.fingerprint;
  if (typeof fingerprint !== "string" || !FINGERPRINT.test(fingerprint)) {
    return problem(400, "fingerprint must be 64 lowercase hex characters.");
  }

  const existing = await load(env, deviceId);

  if (existing && existing.fingerprint === fingerprint) {
    return json(200, view(existing, now));
  }

  const createdAt = now();
  const requestId = crypto.randomUUID();

  const statements = [
    env.DB.prepare(
      `INSERT INTO unlock_request (device_id, request_id, fingerprint, created_at)
       VALUES (?1, ?2, ?3, ?4)
       ON CONFLICT (device_id) DO UPDATE SET
         request_id  = excluded.request_id,
         fingerprint = excluded.fingerprint,
         created_at  = excluded.created_at`,
    ).bind(deviceId, requestId, fingerprint, createdAt),
  ];

  if (existing) {
    statements.push(event(env, deviceId, existing.request_id, "replaced", createdAt));
  }
  statements.push(event(env, deviceId, requestId, "opened", createdAt));

  await env.DB.batch(statements);

  return json(201, view({ request_id: requestId, fingerprint, created_at: createdAt }, now));
}

/**
 * Removes the pending request.
 *
 * Abandoning is always allowed, because it removes a future loosening, which is a
 * tightening. Consuming is only allowed once the wait is served, so a completed
 * request is spent exactly once rather than authorising the same change forever.
 */
async function close(url: URL, env: Env, deviceId: string, now: Clock): Promise<Response> {
  const reason = url.searchParams.get("reason");
  if (reason !== "abandoned" && reason !== "consumed") {
    return problem(400, "reason must be 'abandoned' or 'consumed'.");
  }

  const existing = await load(env, deviceId);
  if (!existing) return problem(404, "No pending request.");

  if (reason === "consumed" && !view(existing, now).complete) {
    return problem(409, "The wait has not been served.");
  }

  await env.DB.batch([
    env.DB.prepare("DELETE FROM unlock_request WHERE device_id = ?1 AND request_id = ?2").bind(
      deviceId,
      existing.request_id,
    ),
    event(env, deviceId, existing.request_id, reason, now()),
  ]);

  return new Response(null, { status: 204 });
}

async function history(env: Env, deviceId: string): Promise<Response> {
  const { results } = await env.DB.prepare(
    `SELECT request_id, kind, at FROM request_event
     WHERE device_id = ?1 ORDER BY id DESC LIMIT 200`,
  )
    .bind(deviceId)
    .all<{ request_id: string; kind: string; at: number }>();

  return json(
    200,
    results.map((r) => ({ requestId: r.request_id, kind: r.kind, atUtc: new Date(r.at).toISOString() })),
  );
}

function load(env: Env, deviceId: string): Promise<StoredRequest | null> {
  return env.DB.prepare(
    "SELECT request_id, fingerprint, created_at FROM unlock_request WHERE device_id = ?1",
  )
    .bind(deviceId)
    .first<StoredRequest>();
}

function event(env: Env, deviceId: string, requestId: string, kind: string, at: number): D1PreparedStatement {
  return env.DB.prepare(
    "INSERT INTO request_event (device_id, request_id, kind, at) VALUES (?1, ?2, ?3, ?4)",
  ).bind(deviceId, requestId, kind, at);
}

function view(stored: StoredRequest, now: Clock) {
  const serverNow = now();

  // Cloudflare's clocks are synchronised, but clamp anyway so a reading that
  // somehow lands before creation reports zero rather than a negative wait.
  const elapsedSeconds = Math.max(0, Math.floor((serverNow - stored.created_at) / 1000));

  return {
    requestId: stored.request_id,
    fingerprint: stored.fingerprint,
    requestedAtUtc: new Date(stored.created_at).toISOString(),
    elapsedSeconds,
    requiredSeconds: REQUIRED_SECONDS,
    complete: elapsedSeconds >= REQUIRED_SECONDS,
    serverNowUtc: new Date(serverNow).toISOString(),
  };
}

/**
 * Checks the bearer secret in constant time.
 *
 * Both sides are hashed first so they are always the same length. Comparing raw
 * values of different lengths would either throw or return early, and an early
 * return leaks the secret's length through timing.
 */
async function isAuthorised(request: Request, secret: string): Promise<boolean> {
  const header = request.headers.get("Authorization") ?? "";
  const presented = header.startsWith("Bearer ") ? header.slice("Bearer ".length) : "";

  const encoder = new TextEncoder();
  const [a, b] = await Promise.all([
    crypto.subtle.digest("SHA-256", encoder.encode(presented)),
    crypto.subtle.digest("SHA-256", encoder.encode(secret)),
  ]);

  return presented.length > 0 && crypto.subtle.timingSafeEqual(a, b);
}

function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json", "Cache-Control": "no-store" },
  });
}

function problem(status: number, title: string): Response {
  return json(status, { title, status });
}
