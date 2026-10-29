import { expect, test } from "vitest";
import type { Focus, Rule } from "./api";
import { PACKS, describeList, entriesOf, packState, withPackAlways, withPackOnList, withoutPackAlways } from "./packs";

const social = PACKS.find(p => p.id === "social")!;
const video = PACKS.find(p => p.id === "video")!;
const focus = (patterns: string[]): Focus => ({ patterns, activeUntilUtc: null, activePatterns: [] });
const scheduled: Rule = { id: "yt", kind: "website", pattern: "reddit.com", tier: "scheduled", windows: [{ day: "monday", start: "18:00", end: "22:00" }], safeSearch: false, tameYouTube: false, createdAtUtc: "2026-10-20T00:00:00Z" };

test("a pack on the focus list reads as during focus blocks", () => {
  expect(packState(social, focus(entriesOf(social)), [])).toBe("focus");
  expect(packState(social, focus(entriesOf(social).slice(1)), [])).toBe("off");
});

test("turning a pack on always only adds rules, leaving existing ones exactly as they were", () => {
  const rules = withPackAlways([scheduled], social);
  expect(rules[0]).toBe(scheduled);
  expect(rules.filter(r => r.pattern === "reddit.com")).toHaveLength(1);
  expect(rules.slice(1).every(r => r.tier === "blocked" && r.windows.length === 0)).toBe(true);
  expect(packState(social, focus([]), [...rules, { ...scheduled, tier: "blocked", id: "r2" }])).toBe("always");
});

test("turning an always pack off removes only its all-day rules", () => {
  const rules = withPackAlways([scheduled], social);
  expect(withoutPackAlways(rules, social)).toEqual([scheduled]);
});

test("moving a pack on and off the list keeps everything else", () => {
  const list = withPackOnList(focus(["discord.com"]), video, true);
  expect(list[0]).toBe("discord.com");
  expect(withPackOnList(focus(list), video, false)).toEqual(["discord.com"]);
});

test("the focus list is described by pack names first", () => {
  expect(describeList([...entriesOf(social), ...entriesOf(video)])).toBe("Social media and Video");
  expect(describeList([...entriesOf(social), "discord.com"])).toBe("Social media and discord.com");
  expect(describeList([])).toBe("Nothing");
});
