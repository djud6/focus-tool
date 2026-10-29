// @vitest-environment happy-dom
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { Plan } from "./Plan";
import * as api from "../api";

vi.mock("../api", async (original) => ({
  ...(await original<typeof import("../api")>()),
  getTasks: vi.fn(), getPlan: vi.fn(), getRecurring: vi.fn(), readDump: vi.fn(), addTask: vi.fn(),
}));

afterEach(() => { cleanup(); vi.resetAllMocks(); });

test("a brain dump is reviewed, edited, then added in the order it was written", async () => {
  vi.mocked(api.getTasks).mockResolvedValue([]);
  vi.mocked(api.getPlan).mockResolvedValue([]);
  vi.mocked(api.getRecurring).mockResolvedValue([]);
  vi.mocked(api.readDump).mockResolvedValue({
    source: "lines",
    tasks: [{ title: "Essay intro", estimateMinutes: 50 }, { title: "Laundry", estimateMinutes: null }],
    events: [],
  });

  render(<Plan />);
  fireEvent.change(screen.getByLabelText("Brain dump"), { target: { value: "Essay intro 50m\nLaundry" } });
  fireEvent.click(screen.getByRole("button", { name: "Turn into tasks" }));

  const second = await screen.findByLabelText("Task 2");
  fireEvent.change(second, { target: { value: "Laundry and dishes" } });
  fireEvent.click(screen.getByRole("button", { name: "Add 2 to today" }));

  await waitFor(() => expect(api.addTask).toHaveBeenCalledTimes(2));
  expect(vi.mocked(api.addTask).mock.calls.map(c => [c[1], c[2]])).toEqual([
    ["Essay intro", 50],
    ["Laundry and dishes", null],
  ]);
});
