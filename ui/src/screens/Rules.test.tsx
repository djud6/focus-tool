// @vitest-environment happy-dom
import { afterEach, expect, test, vi } from "vitest";
import { cleanup, fireEvent, render, screen, waitFor } from "@testing-library/react";
import { Rules } from "./Rules";
import * as api from "../api";
vi.mock("../api", () => ({ getRules: vi.fn(), classify: vi.fn(), propose: vi.fn() }));
const rule: api.Rule = { id: "youtube", kind: "website", pattern: "youtube.com", tier: "scheduled", windows: [{day:"monday",start:"18:00",end:"22:00"},{day:"tuesday",start:"19:00",end:"21:00"}], safeSearch: true, tameYouTube: true, createdAtUtc: "2026-10-20T12:00:00Z" };
const snapshot: api.RuleSetSnapshot = { rules: [rule], version: "v1", savedAtUtc: null };
const classification: api.ChangeClassification = { outcome: "loosening", appliesImmediately: false, requiresWait: true, effectiveAtLocal: "2026-10-22T06:00:00", reasons: [] };
afterEach(() => { cleanup(); vi.resetAllMocks(); });
test("changing YouTube taming preserves all existing schedule windows and safe search", async () => {
  vi.mocked(api.getRules).mockResolvedValue(snapshot);
  vi.mocked(api.classify).mockResolvedValue(classification);
  vi.mocked(api.propose).mockResolvedValue({status:"rejected",classification:{...classification,reasons:[{kind:"refused",target:"website:youtube.com",description:"Service refused this change.",severity:"forbidden"}]}});
  render(<Rules editorOnly initialPattern="youtube.com" />);
  const checkbox = await screen.findByRole("checkbox");
  expect(checkbox).toHaveProperty("checked",true);
  fireEvent.click(checkbox);
  const submit = await screen.findByRole("button",{name:"Request — applies next morning"});
  await waitFor(()=>expect(submit).toHaveProperty("disabled",false));
  fireEvent.click(submit);
  await waitFor(()=>expect(api.propose).toHaveBeenCalledTimes(1));
  const [rules,version] = vi.mocked(api.propose).mock.calls[0];
  expect(version).toBe("v1");
  expect(rules[0]).toEqual({...rule,tameYouTube:false,budgetMinutes:null});
  expect(await screen.findByText("Service refused this change.")).toBeTruthy();
  expect(screen.getByLabelText("URL pattern or process name")).toHaveProperty("value","youtube.com");
});
test("permanent rows offer no editor action", async () => {
  vi.mocked(api.getRules).mockResolvedValue({...snapshot,rules:[{...rule,tier:"permanent"}]});
  render(<Rules />);
  expect(await screen.findByText("No path")).toBeTruthy();
  expect(screen.queryByRole("button",{name:"Edit rule"})).toBeNull();
  expect(api.classify).not.toHaveBeenCalled();
});

test("the taming toggle appears only for scheduled website rules", async () => {
  vi.mocked(api.getRules).mockResolvedValue({...snapshot,rules:[{...rule,kind:"application",pattern:"steam.exe",tier:"blocked",tameYouTube:false}]});
  vi.mocked(api.classify).mockResolvedValue({...classification,outcome:"unchanged",requiresWait:false});
  render(<Rules editorOnly initialPattern="steam.exe" />);
  await screen.findByLabelText("URL pattern or process name");
  expect(screen.queryByRole("checkbox")).toBeNull();
});

test("a second blocked range is submitted alongside the first", async () => {
  vi.mocked(api.getRules).mockResolvedValue({ ...snapshot, rules: [] });
  vi.mocked(api.classify).mockResolvedValue({ ...classification, outcome: "tightening", requiresWait: false, appliesImmediately: true });
  vi.mocked(api.propose).mockResolvedValue({ status: "applied", classification, snapshot });
  render(<Rules editorOnly />);
  fireEvent.change(await screen.findByLabelText("URL pattern or process name"), { target: { value: "youtube.com" } });
  fireEvent.click(screen.getByText("scheduled"));
  fireEvent.click(screen.getByRole("button", { name: "Every day" }));
  fireEvent.change(screen.getByLabelText("Range 1 from"), { target: { value: "12:00" } });
  fireEvent.change(screen.getByLabelText("Range 1 to"), { target: { value: "13:00" } });
  fireEvent.click(screen.getByRole("button", { name: "+ Add another time" }));
  fireEvent.change(screen.getByLabelText("Range 2 from"), { target: { value: "15:00" } });
  fireEvent.change(screen.getByLabelText("Range 2 to"), { target: { value: "17:00" } });
  expect(await screen.findByText("Blocked Every day 12:00–13:00 · Every day 15:00–17:00")).toBeTruthy();
});
