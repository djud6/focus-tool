import { describe, expect, it } from "vitest";
import {
  ALL_RESOURCE_TYPES,
  PERMANENT_PRIORITY,
  applyExclusions,
  collapse,
  normaliseDomain,
  parseList,
  parsePublicSuffixes,
  removePublicSuffixes,
  toRulesets
} from "../src/blocklist";

describe("normaliseDomain", () => {
  it("reads every format the sources use", () => {
    expect(normaliseDomain("example.com")).toBe("example.com");
    expect(normaliseDomain("*.example.com")).toBe("example.com");
    expect(normaliseDomain("0.0.0.0 example.com")).toBe("example.com");
    expect(normaliseDomain("127.0.0.1\texample.com # note")).toBe("example.com");
    expect(normaliseDomain("||example.com^")).toBe("example.com");
    expect(normaliseDomain("  Example.COM.  ")).toBe("example.com");
    expect(normaliseDomain("xn--80ak6aa92e.com")).toBe("xn--80ak6aa92e.com");
  });

  it("drops comments, blanks, addresses and anything malformed", () => {
    for (const line of [
      "",
      "   ",
      "# Title: list",
      "! adblock comment",
      "0.0.0.0 localhost",
      "0.0.0.0 0.0.0.0",
      "192.168.1.1",
      "no_underscores.com",
      "spaces in.com",
      "-leading.com",
      "single",
      "Ünïcode.com",
      "example.com/path"
    ]) {
      expect(normaliseDomain(line), line).toBeNull();
    }
  });
});

describe("parseList", () => {
  it("keeps only valid domains from a mixed list", () => {
    const text = "# header\r\n0.0.0.0 a.com\r\n\r\nb.org\r\nnot valid\r\n*.c.net\r\n";
    expect(parseList(text)).toEqual(["a.com", "b.org", "c.net"]);
  });
});

describe("collapse", () => {
  it("removes duplicates and subdomains already covered by a parent", () => {
    expect(collapse(["b.com", "cdn.a.com", "a.com", "b.com", "x.y.a.com", "a.com.au"])).toEqual([
      "a.com",
      "a.com.au",
      "b.com"
    ]);
  });

  it("never treats a bare public suffix as a parent", () => {
    // "com" is not a listed domain, so nothing under it is dropped because of it.
    expect(collapse(["a.com", "b.com"])).toEqual(["a.com", "b.com"]);
  });
});

describe("public suffixes", () => {
  const suffixes = parsePublicSuffixes("// comment\ncom\nco.uk\n*.ck\n!www.ck\nyolasite.com\n\n");

  it("reads plain, wildcard and exception entries", () => {
    expect([...suffixes].sort()).toEqual(["ck", "co.uk", "com", "www.ck", "yolasite.com"]);
  });

  it("drops a listed suffix but keeps its individual children", () => {
    const { kept, removed } = removePublicSuffixes(["yolasite.com", "bad.yolasite.com", "a.com"], suffixes);
    expect(removed).toEqual(["yolasite.com"]);
    // Removed before collapse, so the specific child is not folded into the suffix.
    expect(collapse(kept)).toEqual(["a.com", "bad.yolasite.com"]);
  });
});

describe("applyExclusions", () => {
  it("removes an excluded domain and its subdomains, and nothing else", () => {
    expect(applyExclusions(["a.com", "cdn.a.com", "aa.com", "b.com"], ["a.com"])).toEqual(["aa.com", "b.com"]);
  });
});

describe("toRulesets", () => {
  const domains = Array.from({ length: 23 }, (_, i) => `site${String(i).padStart(2, "0")}.com`);

  it("packs every domain exactly once", () => {
    const sets = toRulesets(domains, { domainsPerRule: 4, rulesPerSet: 2 });
    const packed = sets.flatMap((s) => s.rules.flatMap((r) => r.condition.requestDomains));
    expect(packed).toEqual(domains);
  });

  it("respects the per-rule and per-set sizes, with ids starting at 1 in each set", () => {
    const sets = toRulesets(domains, { domainsPerRule: 4, rulesPerSet: 2 });
    expect(sets).toHaveLength(3); // 8 + 8 + 7
    for (const set of sets) {
      expect(set.rules.length).toBeLessThanOrEqual(2);
      expect(set.rules.map((r) => r.id)).toEqual(set.rules.map((_, i) => i + 1));
      for (const rule of set.rules) expect(rule.condition.requestDomains.length).toBeLessThanOrEqual(4);
    }
    expect(sets.map((s) => s.id)).toEqual(["adult_1", "adult_2", "adult_3"]);
  });

  it("only ever blocks, on every resource type including page loads, above the plan's rules", () => {
    for (const rule of toRulesets(domains).flatMap((s) => s.rules)) {
      expect(rule.action).toEqual({ type: "block" });
      expect(rule.priority).toBe(PERMANENT_PRIORITY);
      // Omitting resourceTypes would silently exclude main_frame, so it is explicit.
      expect(rule.condition.resourceTypes).toEqual([...ALL_RESOURCE_TYPES]);
      expect(rule.condition.resourceTypes).toContain("main_frame");
    }
  });

  it("produces nothing for an empty list", () => {
    expect(toRulesets([])).toEqual([]);
  });
});
