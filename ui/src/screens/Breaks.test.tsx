// @vitest-environment happy-dom
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, render, screen, fireEvent, waitFor } from "@testing-library/react";
import { Breaks } from "./Breaks";
import * as api from "../api";
vi.mock("../api", () => ({ getBreaks: vi.fn(), getPlannedBreaks: vi.fn(), requestBreak: vi.fn(), cancelBreak: vi.fn(), planBreak: vi.fn(), cancelPlannedBreak: vi.fn(), saveBreakSettings: vi.fn() }));
const idle: api.BreakStatus = {
  state: "idle", planned: false, reason: null, waitRemainingSeconds: null, remainingSeconds: null,
  takenInLastSevenDays: 0, nextWaitMinutes: 0, nextWaitUntilLocal: null,
  earliestPlannedStartLocal: "2026-10-22T06:00:00", settings: { lengthMinutes: 30, waitMinutes: [0, 10, null] },
  pendingSettings: null, pendingSettingsEffectiveAtLocal: null,
};
afterEach(() => { cleanup(); vi.resetAllMocks(); });
function setup(status = idle) {
  vi.mocked(api.getBreaks).mockResolvedValue(status);
  vi.mocked(api.getPlannedBreaks).mockResolvedValue([]);
  render(<Breaks />);
}
test("submits a reason and shorter duration to the service", async () => {
  setup();
  fireEvent.change(await screen.findByLabelText("Reason"), { target: { value: "Lunch" } });
  fireEvent.change(screen.getByLabelText("Minutes"), { target: { value: "15" } });
  fireEvent.click(screen.getByRole("button", { name: "Take a break" }));
  await waitFor(() => expect(api.requestBreak).toHaveBeenCalledWith({ reason: "Lunch", minutes: 15 }));
});
test("warns before an active break ends and can end it early", async () => {
  setup({ ...idle, state: "active", reason: "Lunch", remainingSeconds: 299 });
  expect(await screen.findByText(/Five minutes or less remain/)).toBeTruthy();
  fireEvent.click(screen.getByRole("button", { name: "End break early" }));
  await waitFor(() => expect(api.cancelBreak).toHaveBeenCalledTimes(1));
  expect(api.requestBreak).not.toHaveBeenCalled();
});
test("shows unavailable service without presenting a break request", async () => {
  vi.mocked(api.getBreaks).mockRejectedValue(new Error("Not available yet"));
  vi.mocked(api.getPlannedBreaks).mockResolvedValue([]);
  render(<Breaks />);
  expect(await screen.findByRole("alert")).toHaveProperty("textContent", "Not available yet");
  expect(screen.queryByRole("button", { name: "Take a break" })).toBeNull();
});
