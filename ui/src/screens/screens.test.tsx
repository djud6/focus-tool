// @vitest-environment happy-dom
import { afterEach, beforeEach, expect, test, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import type { ReactNode } from "react";
import * as api from "../api";
import { NavProvider, ServiceProvider, type Nav } from "../service";
import { ToastProvider } from "../ui";
import { PreStart } from "../overlays/PreStart";
import { RuleEditor } from "./Focus";
import { Today } from "./Today";
import { PlanMyDay } from "./Plan";
import { entriesOf, PACKS } from "../packs";

vi.mock("../api", async original => {
  const real = await original<typeof import("../api")>();
  const names = ["getStatus", "getFocus", "getSessions", "startSession", "finishSession", "classify", "propose", "getTasks", "getPlan",
    "getRecurring", "getEvents", "getRules", "readDump", "addTask", "addRecurring", "draftPlan", "savePlan"] as const;
  return { ...real, ...Object.fromEntries(names.map(n => [n, vi.fn()])) };
});

const status = (on = true): api.Status => ({
  enforcementActive: on, enforcementSwitchable: true, trustedTime: "trusted", effectiveTimeZone: "UTC", serviceVersion: "1.0",
  extensions: { edgeLastSeenUtc: null, chromeLastSeenUtc: null, edgeInstalledAutomatically: false, chromeInstalledAutomatically: false },
});
const social = entriesOf(PACKS[0]);

const nav: Nav = { dest: "today", tab: null, go: vi.fn(), openPalette: vi.fn(), openCapture: vi.fn(), startFocus: vi.fn(), openReview: vi.fn() };

function wrap(children: ReactNode) {
  return render(<ToastProvider><ServiceProvider pollMs={60_000}><NavProvider value={nav}>{children}</NavProvider></ServiceProvider></ToastProvider>);
}

beforeEach(() => {
  vi.mocked(api.getStatus).mockResolvedValue(status());
  vi.mocked(api.getFocus).mockResolvedValue({ patterns: social, activeUntilUtc: null, activePatterns: [] });
  vi.mocked(api.getSessions).mockResolvedValue([]);
});
afterEach(() => { cleanup(); vi.resetAllMocks(); localStorage.clear(); });

/* Pre-start: the end time is the promise. */

test("before a focus block starts, it says exactly what is blocked until when, including after stopping early", async () => {
  vi.mocked(api.startSession).mockResolvedValue({ id: "s1", startedAtUtc: new Date().toISOString(), plannedMinutes: 25, phase: "work", outcome: "running", taskId: "t1" });
  wrap(<PreStart request={{ title: "Essay outline", minutes: 25, taskId: "t1" }} onClose={() => undefined} />);

  const ends = new Date(Date.now() + 25 * 60_000);
  const hhmm = `${String(ends.getHours()).padStart(2, "0")}:${String(ends.getMinutes()).padStart(2, "0")}`;
  expect(await screen.findByText(`Blocks Social media until ${hhmm}`)).toBeTruthy();
  expect(screen.getByText(`If you stop early, the timer stops but these stay blocked until ${hhmm}.`)).toBeTruthy();

  fireEvent.click(screen.getByRole("button", { name: "50 min" }));
  fireEvent.click(screen.getByRole("button", { name: /Start focus/ }));
  await waitFor(() => expect(api.startSession).toHaveBeenCalledWith(50, "work", "t1"));
});

test("with blocking off, the dialog says plainly that nothing gets blocked", async () => {
  vi.mocked(api.getStatus).mockResolvedValue(status(false));
  wrap(<PreStart request={{ title: "Read", minutes: 5 }} onClose={() => undefined} />);
  expect(await screen.findByText(/Nothing gets blocked/)).toBeTruthy();
  expect(screen.getByText(/Blocking is switched off/)).toBeTruthy();
});

/* The rule editor: the service decides, the screen says so first. */

const youtube: api.Rule = { id: "youtube", kind: "website", pattern: "youtube.com", tier: "scheduled",
  windows: [{ day: "monday", start: "18:00", end: "22:00" }, { day: "tuesday", start: "19:00", end: "21:00" }],
  safeSearch: true, tameYouTube: true, createdAtUtc: "2026-10-20T12:00:00Z" };
const snapshot: api.RuleSetSnapshot = { rules: [youtube], version: "v1", savedAtUtc: null };
const loosening: api.ChangeClassification = { outcome: "loosening", appliesImmediately: false, requiresWait: true, effectiveAtLocal: "2099-10-22T06:00:00", reasons: [] };

test("turning taming off is a loosening: it says when it applies and keeps the schedule and safe search", async () => {
  vi.mocked(api.classify).mockResolvedValue(loosening);
  vi.mocked(api.propose).mockResolvedValue({ status: "pending", classification: loosening, request: { id: "r", requestedAtTrustedUtc: null, effectiveAtLocal: loosening.effectiveAtLocal, elapsedSeconds: 0, requiredSeconds: 21600, countdownRunning: true, classification: loosening } });
  const done = vi.fn();
  wrap(<RuleEditor snapshot={snapshot} draft={JSON.stringify({ pattern: "youtube.com" })} onDone={done} />);

  const taming = await screen.findByRole("switch", { name: "Tame YouTube outside blocked hours" });
  expect(taming.getAttribute("aria-checked")).toBe("true");
  fireEvent.click(taming);
  const save = await screen.findByRole("button", { name: "Save for tomorrow 06:00" });
  expect(screen.getByText(/This makes blocking looser/)).toBeTruthy();
  fireEvent.click(save);

  await waitFor(() => expect(api.propose).toHaveBeenCalledTimes(1));
  const [rules, version] = vi.mocked(api.propose).mock.calls[0];
  expect(version).toBe("v1");
  expect(rules[0]).toEqual({ ...youtube, tameYouTube: false, budgetMinutes: null });
  await waitFor(() => expect(done).toHaveBeenCalled());
});

test("a new rule with two blocked ranges is proposed whole, and applies at once when stricter", async () => {
  const tightening = { ...loosening, outcome: "tightening" as const, requiresWait: false, appliesImmediately: true, effectiveAtLocal: null };
  vi.mocked(api.classify).mockResolvedValue(tightening);
  vi.mocked(api.propose).mockResolvedValue({ status: "applied", classification: tightening, snapshot });
  wrap(<RuleEditor snapshot={{ ...snapshot, rules: [] }} draft={JSON.stringify({ pattern: "twitch.tv", from: "12:00", to: "13:00" })} onDone={() => undefined} />);

  fireEvent.click(await screen.findByRole("button", { name: "+ Add another time range" }));
  fireEvent.change(screen.getByLabelText("Range 2 from"), { target: { value: "15:00" } });
  fireEvent.change(screen.getByLabelText("Range 2 to"), { target: { value: "17:00" } });
  expect(await screen.findByText("twitch.tv: Blocked Every day 12:00–13:00 · Every day 15:00–17:00.")).toBeTruthy();
  expect(await screen.findByText("Stricter, so it starts right away.")).toBeTruthy();
  fireEvent.click(screen.getByRole("button", { name: "Save rule" }));
  await waitFor(() => expect(api.propose).toHaveBeenCalledTimes(1));
  expect(vi.mocked(api.propose).mock.calls[0][0][0]).toMatchObject({ pattern: "twitch.tv", tier: "scheduled", kind: "website" });
});

test("the built-in adult-content line has no path to change", async () => {
  wrap(<RuleEditor snapshot={{ ...snapshot, rules: [{ ...youtube, pattern: "adult.example", tier: "permanent" }] }} draft={JSON.stringify({ pattern: "adult.example" })} onDone={() => undefined} />);
  expect(await screen.findByText(/can't be changed/)).toBeTruthy();
  expect(screen.getByRole("button", { name: "Save rule" })).toHaveProperty("disabled", true);
  expect(screen.queryByRole("button", { name: "Remove rule" })).toBeNull();
  expect(api.classify).not.toHaveBeenCalled();
});

/* Today: one clear next action. */

function today(tasks: api.Task[] = [], plan: api.PlanBlock[] = []) {
  vi.mocked(api.getTasks).mockResolvedValue(tasks);
  vi.mocked(api.getPlan).mockResolvedValue(plan);
  vi.mocked(api.getRecurring).mockResolvedValue([]);
  vi.mocked(api.getEvents).mockResolvedValue([]);
  vi.mocked(api.getRules).mockResolvedValue({ rules: [], version: "v1", savedAtUtc: null });
}

test("with no plan, Today offers to plan the day or just start five minutes", async () => {
  today([{ id: "t1", date: "2026-10-28", title: "Stats problem set", status: "planned", createdAtUtc: "", estimateMinutes: 50, dueDate: null }]);
  wrap(<Today />);
  expect(await screen.findByRole("button", { name: /Plan my day/ })).toBeTruthy();
  fireEvent.click(screen.getByRole("button", { name: "Or just start: 5 minutes on “Stats problem set”" }));
  expect(nav.startFocus).toHaveBeenCalledWith({ title: "Stats problem set", minutes: 5, taskId: "t1" });
});

test("with a plan, Today names the next focus block and starts it through the confirmation", async () => {
  const later = (h: number) => `${String(Math.min(23, new Date().getHours() + h)).padStart(2, "0")}:00`;
  today([], [{ start: later(1), end: later(2), kind: "focus", title: "Essay outline", taskId: "t2" }]);
  wrap(<Today />);
  expect(await screen.findByRole("heading", { name: "Essay outline" })).toBeTruthy();
  fireEvent.click(screen.getByRole("button", { name: "Start" }));
  expect(nav.startFocus).toHaveBeenCalledWith(expect.objectContaining({ title: "Essay outline", taskId: "t2", fixedMinutes: true }));
});

/* Plan my day: nothing is saved until each step says so. */

test("a brain dump is reviewed, then saved in the order written, then laid out", async () => {
  vi.mocked(api.getTasks).mockResolvedValue([]);
  vi.mocked(api.getPlan).mockResolvedValue([]);
  vi.mocked(api.readDump).mockResolvedValue({ source: "lines", notice: null, events: [], tasks: [{ title: "Essay intro", estimateMinutes: 50 }, { title: "Email professor", estimateMinutes: null }] });
  vi.mocked(api.addTask).mockResolvedValue({} as api.Task);
  vi.mocked(api.draftPlan).mockResolvedValue({ blocks: [{ start: "09:00", end: "09:50", kind: "focus", title: "Essay intro" }], unplaced: [] });
  wrap(<PlanMyDay />);

  fireEvent.change(screen.getByLabelText("Brain dump"), { target: { value: "Essay intro 50m\nEmail professor\nLaundry /tomorrow" } });
  fireEvent.click(screen.getByRole("button", { name: "Turn into tasks" }));
  expect(await screen.findByText("Check the estimates")).toBeTruthy();
  expect(api.readDump).toHaveBeenCalledWith("Essay intro 50m\nEmail professor");
  expect(api.addTask).not.toHaveBeenCalled();

  fireEvent.change(screen.getByLabelText("Task 2"), { target: { value: "Email Prof Lee" } });
  fireEvent.click(screen.getByRole("button", { name: "Looks good, plan my day" }));
  await waitFor(() => expect(api.draftPlan).toHaveBeenCalled());
  const calls = vi.mocked(api.addTask).mock.calls.map(c => [c[1], c[2]]);
  expect(calls).toEqual([["Essay intro", 50], ["Email Prof Lee", 25], ["Laundry", 25]]);
  expect(await screen.findByRole("button", { name: "Accept plan" })).toBeTruthy();
  expect(api.savePlan).not.toHaveBeenCalled();
});
