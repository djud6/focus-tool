import { expect, test } from "vitest";
import type { RecurringEvent, Rule } from "./api";
import { classModeRules, estimateRatio, suggestionsFor } from "./suggestions";
import { blockedRangesFrom } from "./schedule";

const lecture: RecurringEvent = { id: "1", title: "CS 220", day: "monday", start: "10:00", end: "11:15" };
const lab: RecurringEvent = { id: "2", title: "Lab", day: "thursday", start: "14:00", end: "16:00" };

test("class mode blocks social sites exactly during each class, on its own day", () => {
  const rules = classModeRules([], [lecture, lab])!;
  const insta = rules.find(r => r.pattern === "instagram.com")!;
  expect(insta.tier).toBe("scheduled");
  // Different hours on different days cannot read back as one set of ranges...
  expect(blockedRangesFrom(insta.windows)).toBeNull();
  // ...but one class alone reads back as exactly that class.
  expect(blockedRangesFrom(classModeRules([], [lecture])!.find(r => r.pattern === "instagram.com")!.windows))
    .toEqual({ days: ["monday"], ranges: [{ start: 600, end: 675 }] });
});

test("class mode never replaces a rule the person wrote", () => {
  const mine: Rule = { id: "mine", kind: "website", pattern: "reddit.com", tier: "scheduled", windows: [], safeSearch: false, tameYouTube: false, createdAtUtc: "2026-10-01T00:00:00Z" };
  const rules = classModeRules([mine], [lecture])!;
  expect(rules.filter(r => r.pattern === "reddit.com")).toEqual([mine]);
});

test("an empty focus list is the first thing suggested", () => {
  const s = suggestionsFor({ focus: { patterns: [], activeUntilUtc: null, activePatterns: [] }, rules: [], recurring: [lecture] });
  expect(s.map(x => x.kind)).toEqual(["focus-list", "class-mode"]);
});

test("estimate ratios need three tasks before they say anything", () => {
  expect(estimateRatio([{ estimate: 30, tracked: 60 }, { estimate: 30, tracked: 60 }])).toBeNull();
  expect(estimateRatio([{ estimate: 30, tracked: 45 }, { estimate: 60, tracked: 80 }, { estimate: 20, tracked: 30 }])).toBe(1.4);
});
