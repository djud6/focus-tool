import { describe, expect, it } from "vitest";
import {
  batches,
  looksAdult,
  parseRedditBody,
  postFullname,
  postVerdicts,
  redditTarget,
  subredditVerdict,
  userVerdict
} from "../src/reddit";

const target = (url: string) => redditTarget(new URL(url));

describe("redditTarget", () => {
  it("recognises subreddits, including multireddits", () => {
    expect(target("https://www.reddit.com/r/AskReddit/")).toEqual({ kind: "subreddit", names: ["AskReddit"] });
    expect(target("https://old.reddit.com/r/cats+dogs/top/")).toEqual({ kind: "subreddit", names: ["cats", "dogs"] });
  });

  it("recognises posts, with their subreddit where the URL names it", () => {
    expect(target("https://www.reddit.com/r/pics/comments/abc123/some_title/")).toEqual({
      kind: "post",
      id: "abc123",
      subreddit: "pics"
    });
    expect(target("https://www.reddit.com/comments/abc123")).toEqual({ kind: "post", id: "abc123", subreddit: null });
    expect(target("https://www.reddit.com/gallery/abc123")).toEqual({ kind: "post", id: "abc123", subreddit: null });
    expect(target("https://www.reddit.com/user/someone/comments/abc123/x/")).toEqual({
      kind: "post",
      id: "abc123",
      subreddit: null
    });
  });

  it("recognises user profiles under both prefixes", () => {
    expect(target("https://www.reddit.com/user/someone/")).toEqual({ kind: "user", name: "someone" });
    expect(target("https://www.reddit.com/u/someone")).toEqual({ kind: "user", name: "someone" });
  });

  it("treats the home page, aggregates and search as listings, judged post by post", () => {
    for (const url of [
      "https://www.reddit.com/",
      "https://www.reddit.com/r/popular/",
      "https://www.reddit.com/r/all/",
      "https://www.reddit.com/search/?q=x",
      "https://www.reddit.com/best/"
    ]) {
      expect(target(url), url).toEqual({ kind: "listing" });
    }
  });

  it("marks the random adult subreddit shortcut without needing a lookup", () => {
    expect(target("https://www.reddit.com/r/randnsfw")).toEqual({ kind: "subreddit", names: ["randnsfw"] });
  });

  it("ignores other hosts and pages with nothing to judge", () => {
    expect(target("https://notreddit.com/r/x/")).toBeNull();
    expect(target("https://www.reddit.com/settings/")).toBeNull();
  });
});

describe("parseRedditBody", () => {
  it("reads JSON only when Reddit says it is JSON", () => {
    expect(parseRedditBody("application/json; charset=UTF-8", '{"a":1}')).toEqual({ a: 1 });
    // A block page is HTML: that is a refusal, not an answer about the content.
    expect(parseRedditBody("text/html", "<html>blocked</html>")).toBeNull();
    expect(parseRedditBody(null, '{"a":1}')).toBeNull();
    expect(parseRedditBody("application/json", "not json")).toBeNull();
  });
});

describe("subredditVerdict", () => {
  const about = (over18: unknown) => ({ kind: "t5", data: { display_name: "x", over18 } });

  it("reads the adult flag", () => {
    expect(subredditVerdict(200, about(true))).toBe("adult");
    expect(subredditVerdict(200, about(false))).toBe("safe");
    expect(subredditVerdict(200, about(undefined))).toBe("unknown");
  });

  it("treats private, quarantined and banned communities as unknown, so blocked", () => {
    expect(subredditVerdict(403, { reason: "private" })).toBe("unknown");
    expect(subredditVerdict(403, { reason: "quarantined" })).toBe("unknown");
    expect(subredditVerdict(404, { reason: "banned" })).toBe("unknown");
    expect(subredditVerdict(200, { kind: "Listing", data: { children: [] } })).toBe("unknown");
  });

  it("treats a refusal, rate limit or outage as unavailable, not as adult", () => {
    expect(subredditVerdict(403, null)).toBe("unavailable");
    expect(subredditVerdict(429, { message: "Too Many Requests" })).toBe("unavailable");
    expect(subredditVerdict(503, null)).toBe("unavailable");
  });
});

describe("userVerdict", () => {
  it("reads the profile's adult flag", () => {
    expect(userVerdict(200, { kind: "t2", data: { subreddit: { over_18: true } } })).toBe("adult");
    expect(userVerdict(200, { kind: "t2", data: { subreddit: { over_18: false } } })).toBe("safe");
  });

  it("lets Reddit's own page speak for suspended accounts and those without a profile", () => {
    expect(userVerdict(200, { kind: "t2", data: { is_suspended: true } })).toBe("safe");
    expect(userVerdict(200, { kind: "t2", data: { subreddit: null } })).toBe("safe");
  });
});

describe("postVerdicts", () => {
  const listing = (...posts: { name: string; over_18?: boolean }[]) => ({
    kind: "Listing",
    data: { children: posts.map((data) => ({ kind: "t3", data })) }
  });

  it("gives every requested post a verdict, and a missing one is unknown", () => {
    const verdicts = postVerdicts(200, listing({ name: "t3_a", over_18: false }, { name: "t3_b", over_18: true }), [
      "t3_a",
      "t3_b",
      "t3_c"
    ]);
    expect([...verdicts]).toEqual([
      ["t3_a", "safe"],
      ["t3_b", "adult"],
      ["t3_c", "unknown"]
    ]);
  });

  it("ignores posts that were not asked about", () => {
    expect([...postVerdicts(200, listing({ name: "t3_z", over_18: true }), ["t3_a"])]).toEqual([["t3_a", "unknown"]]);
  });

  it("marks every post unavailable when Reddit refuses", () => {
    expect([...postVerdicts(403, null, ["t3_a", "t3_b"]).values()]).toEqual(["unavailable", "unavailable"]);
  });
});

describe("looksAdult", () => {
  const el = (tag: string, attrs: Record<string, string> = {}, classes: string[] = []) => ({
    tagName: tag.toUpperCase(),
    getAttribute: (n: string) => attrs[n] ?? null,
    hasAttribute: (n: string) => n in attrs,
    classList: { contains: (c: string) => classes.includes(c) }
  });

  it("recognises every form of the marker", () => {
    expect(looksAdult(el("shreddit-post", { nsfw: "" }))).toBe(true);
    expect(looksAdult(el("shreddit-post", { "is-nsfw": "true" }))).toBe(true);
    expect(looksAdult(el("div", { "data-nsfw": "true" }))).toBe(true);
    expect(looksAdult(el("div", {}, ["thing", "over18"]))).toBe(true);
    expect(looksAdult(el("xpromo-nsfw-blocking-container"))).toBe(true);
  });

  it("does not match an explicit false or an unmarked post", () => {
    expect(looksAdult(el("div", { "data-nsfw": "false" }))).toBe(false);
    expect(looksAdult(el("shreddit-post", { id: "t3_abc" }))).toBe(false);
  });
});

describe("postFullname", () => {
  it("finds the id in whichever form the front end uses", () => {
    expect(postFullname({ id: "t3_ABC123" })).toBe("t3_abc123");
    expect(postFullname({ dataFullname: "t3_abc123" })).toBe("t3_abc123");
    expect(postFullname({ id: "post-rtjson-content", permalink: "/r/x/comments/abc123/title/" })).toBe("t3_abc123");
    expect(postFullname({ id: "something-else" })).toBeNull();
  });
});

describe("batches", () => {
  it("splits at Reddit's hundred-id limit", () => {
    expect(batches(Array.from({ length: 250 }, (_, i) => i)).map((b) => b.length)).toEqual([100, 100, 50]);
  });
});
