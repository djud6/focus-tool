import { expect, test } from "vitest";
import type { PlanBlock } from "./api";
import { cue, mergeReplan, sessionMinutesFor, withGaps } from "./plan";

const day: PlanBlock[] = [
  { start: "09:00", end: "09:25", kind: "focus", title: "Essay", taskId: "a" },
  { start: "09:25", end: "09:30", kind: "break", title: "Short break" },
  { start: "09:30", end: "09:55", kind: "focus", title: "Essay", taskId: "a" },
  { start: "10:00", end: "11:00", kind: "event", title: "Lecture" },
];

test("inside a focus block, that block is current and the following one is next", () => {
  const c = cue(day, 9 * 60 + 10);

  expect(c.current?.start).toBe("09:00");
  expect(c.leftInCurrent).toBe(15);
  expect(c.next?.start).toBe("09:30");
});

test("on a break, the next focus block is what to start", () => {
  const c = cue(day, 9 * 60 + 27);

  expect(c.current?.kind).toBe("break");
  expect(c.next?.start).toBe("09:30");
  expect(c.untilNext).toBe(3);
});

test("starting late only runs to the end of the block", () => {
  expect(sessionMinutesFor(day[0], 9 * 60 + 10)).toBe(15);
  expect(sessionMinutesFor(day[0], 8 * 60)).toBe(25);
});

test("open stretches of a quarter hour or more show as free", () => {
  const slots = withGaps([{ start: "10:00", end: "11:15", kind: "event", title: "Lecture" }], "08:45", "17:00");
  expect(slots.map(s => `${s.kind} ${s.start}-${s.end}`)).toEqual(["free 08:45-10:00", "event 10:00-11:15", "free 11:15-17:00"]);
  expect(withGaps([{ start: "09:10", end: "10:00", kind: "focus", title: "Essay" }], "09:00", "10:05")).toHaveLength(1);
});

test("a replan keeps what already happened and redraws only the rest", () => {
  const saved = [
    { start: "09:00", end: "09:25", kind: "focus" as const, title: "Essay" },
    { start: "09:25", end: "09:30", kind: "break" as const, title: "Break" },
    { start: "10:00", end: "11:00", kind: "focus" as const, title: "Old plan" },
    { start: "13:00", end: "14:00", kind: "event" as const, title: "Lab" },
  ];
  const draft = [
    { start: "10:30", end: "10:55", kind: "focus" as const, title: "Read" },
    { start: "13:00", end: "14:00", kind: "event" as const, title: "Lab" },
  ];
  expect(mergeReplan(saved, draft, "10:30").map(b => b.title)).toEqual(["Essay", "Break", "Read", "Lab"]);
});
