import { describe, expect, it } from "vitest";
import { blockedPatternFor, blockPageUrl, buildRules, toHost, type EnforcementView } from "../src/rules";

const view = (over: Partial<EnforcementView> = {}): EnforcementView => ({
  blockedWebsites: [],
  safeSearchWebsites: [],
  ...over
});

describe("toHost", () => {
  it("strips scheme, path, and leading wildcards", () => {
    expect(toHost("youtube.com")).toBe("youtube.com");
    expect(toHost("https://youtube.com/watch")).toBe("youtube.com");
    expect(toHost("*://*.reddit.com/*")).toBe("reddit.com");
    expect(toHost("  YouTube.COM  ")).toBe("youtube.com");
  });
});

describe("buildRules", () => {
  it("produces nothing for an empty plan", () => {
    expect(buildRules(view())).toEqual([]);
  });

  it("blocks each site as a document-level block rule", () => {
    const rules = buildRules(view({ blockedWebsites: ["youtube.com"] }));

    expect(rules).toHaveLength(1);
    expect(rules[0].action).toEqual({ type: "block" });
    expect(rules[0].condition.requestDomains).toEqual(["youtube.com"]);
    // Only navigations, so an unrelated resource load is not blocked wholesale.
    expect(rules[0].condition.resourceTypes).toContain("main_frame");
    expect(rules[0].condition.resourceTypes).toContain("sub_frame");
  });

  it("assigns stable, unique, ascending ids so the whole set can be replaced cleanly", () => {
    const rules = buildRules(view({ blockedWebsites: ["a.com", "b.com", "c.com"] }));
    expect(rules.map((r) => r.id)).toEqual([1, 2, 3]);
  });

  it("is deterministic: the same plan yields identical rules", () => {
    const plan = view({ blockedWebsites: ["youtube.com", "reddit.com"], safeSearchWebsites: ["duckduckgo.com"] });
    expect(buildRules(plan)).toEqual(buildRules(plan));
  });

  it("deduplicates hosts that normalise the same", () => {
    const rules = buildRules(view({ blockedWebsites: ["youtube.com", "https://youtube.com/feed", "*.youtube.com"] }));
    expect(rules).toHaveLength(1);
  });

  it("pins DuckDuckGo safe search with a kp redirect, since it has no policy lever", () => {
    const rules = buildRules(view({ safeSearchWebsites: ["duckduckgo.com"] }));

    const redirect = rules.find((r) => r.action.type === "redirect");
    expect(redirect).toBeDefined();
    expect(redirect!.condition.regexFilter).toContain("duckduckgo");
    // The filter must not match a URL that already has kp, or the redirect would loop.
    expect(redirect!.condition.regexFilter).toContain("kp=");
  });

  it("does not add a redirect for Google or Bing, which the browser policy covers", () => {
    const rules = buildRules(view({ safeSearchWebsites: ["google.com", "bing.com"] }));
    expect(rules.filter((r) => r.action.type === "redirect")).toHaveLength(0);
  });

  it("gives blocks a higher priority than redirects, so a blocked engine is blocked not redirected", () => {
    const rules = buildRules(view({
      blockedWebsites: ["duckduckgo.com"],
      safeSearchWebsites: ["duckduckgo.com"]
    }));

    const block = rules.find((r) => r.action.type === "block")!;
    const redirect = rules.find((r) => r.action.type === "redirect")!;
    expect(block.priority).toBeGreaterThan(redirect.priority);
  });
});

describe("blockedPatternFor", () => {
  const view = { blockedWebsites: ["youtube.com", "chess.com/play/*"], safeSearchWebsites: [] };

  it("finds the pattern for the host and its subdomains", () => {
    expect(blockedPatternFor(view, "https://youtube.com/watch?v=1")).toBe("youtube.com");
    expect(blockedPatternFor(view, "https://m.youtube.com/")).toBe("youtube.com");
    expect(blockedPatternFor(view, "https://www.chess.com/home")).toBe("chess.com/play/*");
  });

  it("does not match a host that only ends with the same letters", () => {
    expect(blockedPatternFor(view, "https://notyoutube.com/")).toBeNull();
  });

  it("returns null for what the plan does not cover, or for nonsense", () => {
    expect(blockedPatternFor(view, "https://example.com/")).toBeNull();
    expect(blockedPatternFor(view, "not a url")).toBeNull();
  });
});

describe("blockPageUrl", () => {
  it("carries the pattern and the original address, encoded", () => {
    expect(blockPageUrl("chrome-extension://id/block-page.html", "youtube.com", "https://youtube.com/watch?v=1&t=2"))
      .toBe("chrome-extension://id/block-page.html?pattern=youtube.com&url=https%3A%2F%2Fyoutube.com%2Fwatch%3Fv%3D1%26t%3D2");
  });
});
