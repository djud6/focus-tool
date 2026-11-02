// @vitest-environment happy-dom
import { afterEach, expect, test } from "vitest";
import { cleanup, render, screen } from "@testing-library/react";
import { ExtensionSetupSteps } from "./extension-setup";

afterEach(cleanup);

const seen = (edge: boolean, chrome: boolean) => ({
  edgeLastSeenUtc: null, chromeLastSeenUtc: null, edgeInstalledAutomatically: edge, chromeInstalledAutomatically: chrome,
});

test("unpublished, both browsers load the folder", () => {
  render(<ExtensionSetupSteps seen={seen(false, false)} />);
  expect(screen.getByText("Load unpacked")).toBeTruthy();
  expect(screen.queryByText(/automatically/)).toBeNull();
});

test("published in both stores, nothing to load", () => {
  render(<ExtensionSetupSteps seen={seen(true, true)} />);
  expect(screen.getByText(/Edge and Chrome get the extension/)).toBeTruthy();
  expect(screen.queryByText("Load unpacked")).toBeNull();
});

test("published in one store, only the other browser has steps", () => {
  render(<ExtensionSetupSteps seen={seen(true, false)} />);
  expect(screen.getByText(/Edge gets the extension/)).toBeTruthy();
  expect(screen.getByText("chrome://extensions")).toBeTruthy();
  expect(screen.queryByText("edge://extensions")).toBeNull();
});
