import { expect, test } from "vitest";
import { parseBlockCommand, parseCapture } from "./quick";

const wed = new Date(2026, 9, 28, 10, 0);

test("a captured thought keeps its title and reads a trailing estimate", () => {
  expect(parseCapture("email prof lee about the lab 10m", wed)).toEqual({ title: "email prof lee about the lab", minutes: 10, date: "2026-10-28", tomorrow: false });
  expect(parseCapture("read chapter 4 1h30", wed)?.minutes).toBe(90);
  expect(parseCapture("essay 1.5h", wed)?.minutes).toBe(90);
});

test("/tomorrow moves a thought to the next day, wherever it is written", () => {
  expect(parseCapture("laundry /tomorrow", wed)).toEqual({ title: "laundry", minutes: null, date: "2026-10-29", tomorrow: true });
  expect(parseCapture("/tomorrow call mum 15m", wed)?.title).toBe("call mum");
});

test("an empty or time-only thought is not a task", () => {
  expect(parseCapture("   ", wed)).toBeNull();
  expect(parseCapture("/tomorrow", wed)).toBeNull();
});

test("block commands read a site and an optional range", () => {
  expect(parseBlockCommand("block twitch 9-5")).toEqual({ pattern: "twitch.tv", from: "09:00", to: "17:00" });
  expect(parseBlockCommand("block reddit.com 21:30-23:00")).toEqual({ pattern: "reddit.com", from: "21:30", to: "23:00" });
  expect(parseBlockCommand("block https://www.youtube.com/")).toEqual({ pattern: "youtube.com", from: null, to: null });
});

test("block commands keep apps as apps", () => {
  expect(parseBlockCommand("block steam.exe")).toEqual({ pattern: "steam.exe", from: null, to: null });
  expect(parseBlockCommand("block steam")?.pattern).toBe("steam.exe");
  expect(parseBlockCommand("block myblog")?.pattern).toBe("myblog.com");
});

test("anything else is not a block command", () => {
  expect(parseBlockCommand("plan my day")).toBeNull();
  expect(parseBlockCommand("block")).toBeNull();
});
