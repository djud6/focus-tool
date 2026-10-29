import { expect, test } from "vitest";
import { blockedRangesFrom, describeSchedule, windowsForBlocked, type Day } from "./schedule";

const EVERY_DAY: Day[] = ["monday", "tuesday", "wednesday", "thursday", "friday", "saturday", "sunday"];
const NOON_AND_AFTERNOON = [
  { start: 12 * 60, end: 13 * 60 },
  { start: 15 * 60, end: 17 * 60 },
];

test("two blocked ranges leave three allowed windows a day", () => {
  const windows = windowsForBlocked(["monday"], NOON_AND_AFTERNOON);
  const monday = windows.filter((w) => w.day === "monday").map((w) => `${w.start}-${w.end}`).sort();

  expect(monday).toEqual(["00:00-12:00", "13:00-15:00", "17:00-00:00"]);
  expect(describeSchedule(windows)).toBe("Blocked Mon 12:00–13:00 · Mon 15:00–17:00");
});

test("a schedule written with several ranges reads back as those ranges", () => {
  const windows = windowsForBlocked(EVERY_DAY, NOON_AND_AFTERNOON);

  expect(blockedRangesFrom(windows)).toEqual({ days: EVERY_DAY, ranges: NOON_AND_AFTERNOON });
});

test("days with different hours cannot be read back as one set of ranges", () => {
  const windows = [
    ...windowsForBlocked(["monday"], [{ start: 9 * 60, end: 10 * 60 }]).filter((w) => w.day === "monday"),
    ...windowsForBlocked(["tuesday"], [{ start: 11 * 60, end: 12 * 60 }]).filter((w) => w.day !== "monday"),
  ];

  expect(blockedRangesFrom(windows)).toBeNull();
});
