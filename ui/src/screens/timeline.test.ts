import { expect, test } from "vitest";
import type { PlanBlock } from "../api";
import { resize, swapFocus } from "./Plan";

const day: PlanBlock[] = [
  { start: "09:00", end: "09:25", kind: "focus", title: "Essay", taskId: "a" },
  { start: "09:25", end: "09:30", kind: "break", title: "Break" },
  { start: "09:30", end: "09:55", kind: "focus", title: "Read", taskId: "b" },
  { start: "10:00", end: "11:00", kind: "event", title: "Lecture" },
];

test("lengthening a block moves what follows, up to the next fixed event", () => {
  const out = resize(day, 0, 5)!;
  expect(out.map(b => `${b.start}-${b.end}`)).toEqual(["09:00-09:30", "09:30-09:35", "09:35-10:00", "10:00-11:00"]);
});

test("a change that would run into a fixed event, or shrink a block to nothing, is refused", () => {
  expect(resize(day, 0, 10)).toBeNull();
  expect(resize(day, 0, -25)).toBeNull();
});

test("moving a block swaps what two focus blocks hold and leaves the times alone", () => {
  const out = swapFocus(day, 2, -1);
  expect(out.map(b => b.title)).toEqual(["Read", "Break", "Essay", "Lecture"]);
  expect(out.map(b => b.start)).toEqual(day.map(b => b.start));
  expect(swapFocus(day, 0, -1)).toBe(day);
});
