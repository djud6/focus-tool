/**
 * Reddit adult content, decided from Reddit's own flags. Pure: URL parsing and
 * the reading of Reddit's JSON live here and are tested; the content script only
 * wires them to the page.
 *
 * Reddit marks adult content in its data, not only in its markup. A subreddit
 * carries `over18`, a post carries `over_18` (set for every post in an adult
 * subreddit as well as for posts individually marked), and a user profile's
 * backing subreddit carries `over_18`. Those flags are what the page itself is
 * built from, so they are more reliable than any class name or attribute, which
 * Reddit changes between its old, new and current front ends.
 *
 * The policy is that Reddit adult content is never available, including inside a
 * window where Reddit itself is allowed. So when Reddit answers but does not
 * vouch for something, it is treated as adult: a private or quarantined
 * community is blocked, and a post missing from the answer stays hidden.
 *
 * The one exception is Reddit refusing the check altogether. Reddit blocks its
 * JSON endpoints for traffic it takes to be automated, and when that happens the
 * answer says nothing about the content. Treating it as adult would block every
 * page on Reddit, so it is "unavailable" instead, and the page's own adult
 * markers decide. That fallback is weaker, and it is only the fallback.
 */

export type RedditTarget =
  | { readonly kind: "subreddit"; readonly names: readonly string[] }
  | { readonly kind: "post"; readonly id: string; readonly subreddit: string | null }
  | { readonly kind: "user"; readonly name: string }
  | { readonly kind: "listing" };

/** Reddit's own aggregate listings, which are not subreddits and have no about page. */
const AGGREGATES = new Set(["all", "popular", "friends", "mod", "random", "randnsfw", "myrandom", "home"]);

const NAME = /^[a-z0-9_-]{1,32}$/i;
const POST_ID = /^[a-z0-9]{3,12}$/i;

/** True for any Reddit host the content script runs on. */
export function isRedditHost(hostname: string): boolean {
  const host = hostname.toLowerCase();
  return host === "reddit.com" || host.endsWith(".reddit.com");
}

/**
 * What a Reddit URL shows, which decides what has to be checked.
 *
 * A post is checked as a post and, where the URL names it, as a subreddit too,
 * so a post in an adult subreddit is caught even before its own data loads.
 * Returns null for pages with nothing to classify, such as settings.
 */
export function redditTarget(url: URL): RedditTarget | null {
  if (!isRedditHost(url.hostname)) return null;

  const parts = url.pathname.split("/").filter(Boolean).map(decodeURIComponent);
  const [first, second, third, fourth] = parts.map((p) => p.toLowerCase());

  if (parts.length === 0) return { kind: "listing" };

  // Reddit's random-adult-subreddit shortcut is adult by definition.
  if (first === "r" && second === "randnsfw") return { kind: "subreddit", names: ["randnsfw"] };

  if (first === "r" && second) {
    if (third === "comments" && fourth && POST_ID.test(fourth)) {
      return { kind: "post", id: fourth, subreddit: AGGREGATES.has(second) ? null : parts[1] };
    }
    // Multireddits are joined with "+", and every member must pass.
    const names = parts[1].split("+").filter((n) => NAME.test(n) && !AGGREGATES.has(n.toLowerCase()));
    return names.length === 0 ? { kind: "listing" } : { kind: "subreddit", names };
  }

  if ((first === "comments" || first === "gallery" || first === "video") && second && POST_ID.test(second)) {
    return { kind: "post", id: second, subreddit: null };
  }

  if ((first === "user" || first === "u") && second && NAME.test(parts[1])) {
    // A post submitted to a profile lives under the user path.
    if (third === "comments" && fourth && POST_ID.test(fourth)) {
      return { kind: "post", id: fourth, subreddit: null };
    }
    return { kind: "user", name: parts[1] };
  }

  if (first === "search" || first === "best" || first === "hot" || first === "new" || first === "top" || first === "rising") {
    return { kind: "listing" };
  }

  return null;
}

/** Where to read a subreddit's adult flag. */
export const subredditAboutPath = (name: string) => `/r/${encodeURIComponent(name)}/about.json`;

/** Where to read a user profile's adult flag. */
export const userAboutPath = (name: string) => `/user/${encodeURIComponent(name)}/about.json`;

/** Where to read the adult flag of up to 100 posts at once, by fullname ("t3_abc"). */
export const postsInfoPath = (fullnames: readonly string[]) =>
  `/api/info.json?raw_json=1&id=${fullnames.map(encodeURIComponent).join(",")}`;

/**
 * The result of checking one thing.
 *
 * "unknown": Reddit answered but did not vouch for it. Treated as adult.
 * "unavailable": Reddit refused to answer at all. The page's markers decide.
 */
export type Verdict = "adult" | "safe" | "unknown" | "unavailable";

/**
 * Parses a response body, distinguishing Reddit's JSON from anything else.
 *
 * A refusal comes back as an HTML block page, often with a 403, so the status
 * alone cannot tell "this community is private" from "you look like a bot".
 * Only a JSON body is Reddit talking about the content.
 */
export function parseRedditBody(contentType: string | null, text: string): unknown | null {
  if (!contentType || !contentType.toLowerCase().includes("json")) return null;
  try {
    return JSON.parse(text) as unknown;
  } catch {
    return null;
  }
}

/**
 * A subreddit's verdict from its about.json response.
 *
 * Reddit answers an adult subreddit with `data.over18: true`. A banned, private
 * or quarantined subreddit answers with an error status or a different shape,
 * and that is "unknown", so it is blocked: the policy fails closed.
 */
export function subredditVerdict(status: number, body: unknown | null): Verdict {
  if (body === null || status === 429 || status >= 500) return "unavailable";
  if (status !== 200) return "unknown";
  const data = objectAt(body, "data");
  if (objectAt(body, "kind") !== "t5" || data === null) return "unknown";
  const flag = (data as Record<string, unknown>).over18;
  return flag === true ? "adult" : flag === false ? "safe" : "unknown";
}

/** A user profile's verdict from its about.json response. */
export function userVerdict(status: number, body: unknown | null): Verdict {
  if (body === null || status === 429 || status >= 500) return "unavailable";
  if (status !== 200) return "unknown";
  const data = objectAt(body, "data");
  if (objectAt(body, "kind") !== "t2" || data === null) return "unknown";
  const record = data as Record<string, unknown>;
  // A suspended or shadow-banned account has no profile subreddit. There is no
  // content to show either way, so it is safe to let Reddit's own page say so.
  if (record.is_suspended === true) return "safe";
  const profile = record.subreddit;
  if (profile === null || profile === undefined) return "safe";
  const flag = (profile as Record<string, unknown>).over_18;
  return flag === true ? "adult" : flag === false ? "safe" : "unknown";
}

/**
 * Verdicts for posts from an /api/info.json response.
 *
 * Every requested fullname gets a verdict. One missing from the response, which
 * Reddit does for removed posts, is "unknown" and so stays hidden.
 */
export function postVerdicts(
  status: number,
  body: unknown | null,
  requested: readonly string[]
): Map<string, Verdict> {
  if (body === null || status === 429 || status >= 500) {
    return new Map(requested.map((id) => [id, "unavailable" as Verdict]));
  }
  const out = new Map<string, Verdict>(requested.map((id) => [id, "unknown" as Verdict]));
  if (status !== 200) return out;

  const children = objectAt(objectAt(body, "data"), "children");
  if (!Array.isArray(children)) return out;

  for (const child of children) {
    const data = objectAt(child, "data") as Record<string, unknown> | null;
    if (!data || typeof data.name !== "string" || !out.has(data.name)) continue;
    out.set(data.name, data.over_18 === true ? "adult" : data.over_18 === false ? "safe" : "unknown");
  }

  return out;
}

/**
 * A post fullname ("t3_abc123") from the attributes and links a post element
 * carries, across Reddit's front ends. Null when none is recognisable.
 */
export function postFullname(attrs: {
  id?: string | null;
  dataFullname?: string | null;
  postId?: string | null;
  permalink?: string | null;
}): string | null {
  for (const candidate of [attrs.id, attrs.dataFullname, attrs.postId]) {
    if (candidate && /^t3_[a-z0-9]{3,12}$/i.test(candidate)) return candidate.toLowerCase();
  }
  const match = attrs.permalink ? /\/comments\/([a-z0-9]{3,12})(?:\/|$)/i.exec(attrs.permalink) : null;
  return match ? `t3_${match[1].toLowerCase()}` : null;
}

/**
 * Whether an element carries one of Reddit's adult markers.
 *
 * Reddit has three front ends with different markup, and changes them, so this
 * checks every form the flag has taken rather than one: a boolean attribute such
 * as nsfw or is-nsfw on the current front end, data-nsfw and the over18 class on
 * old Reddit, and any element whose tag names nsfw, such as the adult-content
 * gate. It is deliberately broad; a false match only hides something.
 */
export function looksAdult(el: {
  tagName: string;
  getAttribute(name: string): string | null;
  hasAttribute(name: string): boolean;
  classList: { contains(name: string): boolean };
}): boolean {
  if (el.tagName.toLowerCase().includes("nsfw")) return true;
  if (el.classList.contains("over18") || el.classList.contains("nsfw")) return true;

  for (const name of ["nsfw", "is-nsfw", "data-nsfw", "over18", "over-18", "data-over18", "data-is-nsfw"]) {
    if (!el.hasAttribute(name)) continue;
    const value = (el.getAttribute(name) ?? "").trim().toLowerCase();
    if (value !== "false" && value !== "0") return true;
  }

  return false;
}

/** Splits a list into batches of at most `size`, for Reddit's 100-id limit. */
export function batches<T>(items: readonly T[], size = 100): T[][] {
  const out: T[][] = [];
  for (let i = 0; i < items.length; i += size) out.push(items.slice(i, i + size));
  return out;
}

function objectAt(value: unknown, key: string): unknown {
  if (value === null || typeof value !== "object") return null;
  return (value as Record<string, unknown>)[key] ?? null;
}
