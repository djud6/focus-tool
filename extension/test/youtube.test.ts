import { describe, expect, it } from "vitest";
import { isTamed, shortsToWatch } from "../src/youtube";

describe("isTamed", () => {
  it("tames YouTube and its subdomains when a tamed pattern covers them", () => {
    expect(isTamed(["youtube.com"], "www.youtube.com")).toBe(true);
    expect(isTamed(["youtube.com"], "youtube.com")).toBe(true);
  });

  it("does nothing when no rule asks for it", () => {
    expect(isTamed([], "www.youtube.com")).toBe(false);
    expect(isTamed(["reddit.com"], "www.youtube.com")).toBe(false);
  });
});

describe("shortsToWatch", () => {
  it("opens a Short as an ordinary video", () => {
    expect(shortsToWatch("https://www.youtube.com/shorts/abc_123-X?feature=share"))
      .toBe("https://www.youtube.com/watch?v=abc_123-X");
  });

  it("leaves everything else alone", () => {
    expect(shortsToWatch("https://www.youtube.com/watch?v=abc")).toBeNull();
    expect(shortsToWatch("not a url")).toBeNull();
  });
});
