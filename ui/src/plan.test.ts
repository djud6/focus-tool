import { expect, test } from "vitest";
import type { PlanBlock } from "./api";
import { cue, sessionMinutesFor } from "./plan";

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
