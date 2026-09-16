import { describe, expect, it } from "vitest";
import { computeUpdate } from "../src/apply";
import { buildRules } from "../src/rules";

describe("computeUpdate", () => {
  it("removes whatever is currently applied and adds the desired set", () => {
    const desired = buildRules({ blockedWebsites: ["youtube.com"], safeSearchWebsites: [] });
    const update = computeUpdate([7, 8, 9], desired);

    expect(update.removeRuleIds).toEqual([7, 8, 9]);
    expect(update.addRules).toEqual(desired);
  });

  it("clears everything when the desired set is empty, e.g. a window opening", () => {
    const update = computeUpdate([1, 2], buildRules({ blockedWebsites: [], safeSearchWebsites: [] }));

    expect(update.removeRuleIds).toEqual([1, 2]);
    expect(update.addRules).toEqual([]);
  });

  it("adds from nothing on a first run", () => {
    const desired = buildRules({ blockedWebsites: ["reddit.com"], safeSearchWebsites: [] });
    const update = computeUpdate([], desired);

    expect(update.removeRuleIds).toEqual([]);
    expect(update.addRules).toHaveLength(1);
  });
});
