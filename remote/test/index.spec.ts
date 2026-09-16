import { SELF } from "cloudflare:test";
import { env } from "cloudflare:workers";
import { describe, expect, it } from "vitest";
import { handle, REQUIRED_SECONDS, type Env } from "../src/store";

const SECRET = "test-secret";
const DAY = 24 * 60 * 60 * 1000;
const START = Date.UTC(2026, 8, 15, 9, 0, 0);

/** A clock the test moves by hand. The Worker never sees any other. */
function clock(start = START) {
  let t = start;
  const now = () => t;
  now.advance = (ms: number) => {
    t += ms;
  };
  return now;
}

/** A device id unique to each test, so tests cannot see each other's rows. */
const device = () => `test-${crypto.randomUUID()}`;

const fingerprint = (seed: string) => seed.repeat(64).slice(0, 64);
const A = fingerprint("a");
const B = fingerprint("b");

function call(
  now: () => number,
  method: string,
  path: string,
  body?: unknown,
  options: { secret?: string | null; env?: Env } = {},
) {
  const headers = new Headers({ "Content-Type": "application/json" });
  const secret = options.secret === undefined ? SECRET : options.secret;
  if (secret !== null) headers.set("Authorization", `Bearer ${secret}`);

  const request = new Request(`https://store.example${path}`, {
    method,
    headers,
    body: body === undefined ? undefined : JSON.stringify(body),
  });

  return handle(request, options.env ?? (env as unknown as Env), now);
}

describe("authentication", () => {
  it("refuses a request with no secret", async () => {
    const res = await call(clock(), "GET", "/v1/time", undefined, { secret: null });
    expect(res.status).toBe(401);
  });

  it("refuses a wrong secret", async () => {
    const res = await call(clock(), "GET", "/v1/time", undefined, { secret: "nope" });
    expect(res.status).toBe(401);
  });

  it("fails closed when no secret is configured, rather than opening up", async () => {
    const unconfigured = { ...(env as unknown as Env), API_SECRET: undefined };
    const res = await call(clock(), "GET", "/v1/time", undefined, { env: unconfigured });
    expect(res.status).toBe(503);
  });
});

describe("time", () => {
  it("reports the server's clock, which makes this a trusted time source too", async () => {
    const res = await call(clock(), "GET", "/v1/time");
    expect(res.status).toBe(200);
    expect(await res.json()).toEqual({ utc: new Date(START).toISOString() });
  });
});

describe("opening a request", () => {
  it("starts the wait from zero on the server's clock", async () => {
    const d = device();
    const res = await call(clock(), "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    expect(res.status).toBe(201);
    const body = await res.json<Record<string, unknown>>();
    expect(body.elapsedSeconds).toBe(0);
    expect(body.requiredSeconds).toBe(REQUIRED_SECONDS);
    expect(body.complete).toBe(false);
    expect(body.requestedAtUtc).toBe(new Date(START).toISOString());
  });

  /**
   * The property the whole store exists for. Nothing a client sends can set when
   * the wait began, so claiming to have started last week achieves nothing.
   */
  it("ignores any creation time the client tries to supply", async () => {
    const d = device();
    const lastWeek = new Date(START - 8 * DAY).toISOString();

    const res = await call(clock(), "PUT", `/v1/devices/${d}/request`, {
      fingerprint: A,
      requestedAtUtc: lastWeek,
      created_at: START - 8 * DAY,
      elapsedSeconds: REQUIRED_SECONDS,
    });

    const body = await res.json<Record<string, unknown>>();
    expect(body.requestedAtUtc).toBe(new Date(START).toISOString());
    expect(body.elapsedSeconds).toBe(0);
    expect(body.complete).toBe(false);
  });

  it("rejects a malformed fingerprint", async () => {
    const res = await call(clock(), "PUT", `/v1/devices/${device()}/request`, { fingerprint: "not-a-hash" });
    expect(res.status).toBe(400);
  });

  it("rejects a malformed device id", async () => {
    const res = await call(clock(), "PUT", "/v1/devices/x/request", { fingerprint: A });
    expect(res.status).toBe(400);
  });
});

describe("the countdown", () => {
  it("advances with server time", async () => {
    const now = clock();
    const d = device();
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    now.advance(3 * DAY);
    const body = await (await call(now, "GET", `/v1/devices/${d}/request`)).json<Record<string, unknown>>();

    expect(body.elapsedSeconds).toBe(3 * 24 * 60 * 60);
    expect(body.complete).toBe(false);
  });

  it("is not complete one second before seven days", async () => {
    const now = clock();
    const d = device();
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    now.advance(7 * DAY - 1000);
    const body = await (await call(now, "GET", `/v1/devices/${d}/request`)).json<Record<string, unknown>>();

    expect(body.complete).toBe(false);
  });

  it("is complete at exactly seven days", async () => {
    const now = clock();
    const d = device();
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    now.advance(7 * DAY);
    const body = await (await call(now, "GET", `/v1/devices/${d}/request`)).json<Record<string, unknown>>();

    expect(body.complete).toBe(true);
  });

  it("resubmitting the same proposal keeps the clock running", async () => {
    const now = clock();
    const d = device();
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    now.advance(5 * DAY);
    const res = await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    expect(res.status).toBe(200);
    expect((await res.json<Record<string, unknown>>()).elapsedSeconds).toBe(5 * 24 * 60 * 60);
  });

  /**
   * Any change to what is being asked for costs the full seven days again, which
   * is what stops a request being nudged toward something better mid-wait.
   */
  it("submitting a different proposal restarts the wait from zero", async () => {
    const now = clock();
    const d = device();
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    now.advance(6 * DAY);
    const res = await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: B });

    expect(res.status).toBe(201);
    const body = await res.json<Record<string, unknown>>();
    expect(body.elapsedSeconds).toBe(0);
    expect(body.fingerprint).toBe(B);
  });

  it("keeps devices separate", async () => {
    const now = clock();
    const first = device();
    const second = device();

    await call(now, "PUT", `/v1/devices/${first}/request`, { fingerprint: A });
    now.advance(4 * DAY);
    await call(now, "PUT", `/v1/devices/${second}/request`, { fingerprint: A });

    const a = await (await call(now, "GET", `/v1/devices/${first}/request`)).json<Record<string, unknown>>();
    const b = await (await call(now, "GET", `/v1/devices/${second}/request`)).json<Record<string, unknown>>();

    expect(a.elapsedSeconds).toBe(4 * 24 * 60 * 60);
    expect(b.elapsedSeconds).toBe(0);
  });
});

describe("closing a request", () => {
  it("can always be abandoned", async () => {
    const now = clock();
    const d = device();
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    const res = await call(now, "DELETE", `/v1/devices/${d}/request?reason=abandoned`);
    expect(res.status).toBe(204);
    expect((await call(now, "GET", `/v1/devices/${d}/request`)).status).toBe(404);
  });

  it("cannot be consumed before the wait is served", async () => {
    const now = clock();
    const d = device();
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    now.advance(7 * DAY - 1000);
    const res = await call(now, "DELETE", `/v1/devices/${d}/request?reason=consumed`);

    expect(res.status).toBe(409);
    expect((await call(now, "GET", `/v1/devices/${d}/request`)).status).toBe(200);
  });

  /** Spent exactly once, so a served request cannot authorise the same change forever. */
  it("can be consumed once served, and is then gone", async () => {
    const now = clock();
    const d = device();
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });

    now.advance(7 * DAY);
    expect((await call(now, "DELETE", `/v1/devices/${d}/request?reason=consumed`)).status).toBe(204);
    expect((await call(now, "GET", `/v1/devices/${d}/request`)).status).toBe(404);
  });

  it("requires a reason", async () => {
    const d = device();
    await call(clock(), "PUT", `/v1/devices/${d}/request`, { fingerprint: A });
    expect((await call(clock(), "DELETE", `/v1/devices/${d}/request`)).status).toBe(400);
  });
});

describe("history", () => {
  it("records every step, newest first, where the laptop cannot rewrite it", async () => {
    const now = clock();
    const d = device();

    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: A });
    now.advance(DAY);
    await call(now, "PUT", `/v1/devices/${d}/request`, { fingerprint: B });
    now.advance(DAY);
    await call(now, "DELETE", `/v1/devices/${d}/request?reason=abandoned`);

    const events = await (await call(now, "GET", `/v1/devices/${d}/history`)).json<Array<{ kind: string }>>();

    expect(events.map((e) => e.kind)).toEqual(["abandoned", "opened", "replaced", "opened"]);
  });
});

describe("wiring", () => {
  it("serves requests through the deployed entry point", async () => {
    const res = await SELF.fetch("https://store.example/v1/time", {
      headers: { Authorization: `Bearer ${SECRET}` },
    });

    expect(res.status).toBe(200);
    const body = await res.json<{ utc: string }>();
    expect(Number.isNaN(Date.parse(body.utc))).toBe(false);
  });
});

describe("entry module", () => {
  /**
   * The Workers runtime treats every named export of the entry module as a possible
   * entry point and refuses to start if one is not a handler. A helper exported from
   * here once passed every test above and then stopped the real runtime. This keeps
   * that from happening again silently.
   */
  it("exports nothing but the default handler", async () => {
    const entry = await import("../src/index");
    expect(Object.keys(entry)).toEqual(["default"]);
  });
});
