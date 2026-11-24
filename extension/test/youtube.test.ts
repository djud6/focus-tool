import { describe, expect, it } from "vitest";
import { allowedChannels, channelFromPath, isTamed, limitedVerdict, shortsToWatch } from "../src/youtube";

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

describe("allowedChannels", () => {
  const limits = [{ pattern: "youtube.com", channels: ["@3blue1brown", "@veritasium"] }];

  it("limits YouTube to the named channels", () => {
    expect(allowedChannels(limits, "www.youtube.com")).toEqual(["@3blue1brown", "@veritasium"]);
  });

  it("leaves a host no limit covers alone", () => {
    expect(allowedChannels([], "www.youtube.com")).toBeNull();
    expect(allowedChannels([{ pattern: "reddit.com", channels: ["@x"] }], "www.youtube.com")).toBeNull();
  });

  it("keeps only the channels every covering limit names", () => {
    expect(allowedChannels([...limits, { pattern: "www.youtube.com", channels: ["@3blue1brown"] }], "www.youtube.com"))
      .toEqual(["@3blue1brown"]);
  });
});

describe("channelFromPath", () => {
  it("reads a handle or a channel id, in the service's form", () => {
    expect(channelFromPath("/@3Blue1Brown/videos")).toBe("@3blue1brown");
    expect(channelFromPath("/channel/UCYO_jab_esuFRV4b17AJtAw")).toBe("UCYO_jab_esuFRV4b17AJtAw");
  });

  it("finds no channel elsewhere", () => {
    expect(channelFromPath("/")).toBeNull();
    expect(channelFromPath("/results")).toBeNull();
    expect(channelFromPath("/channel/nonsense")).toBeNull();
  });
});

describe("limitedVerdict", () => {
  const channels = ["@3blue1brown"];
  const watch = "https://www.youtube.com/watch?v=abc";

  it("shows a video from an allowed channel", () => {
    expect(limitedVerdict(watch, channels, "/@3blue1brown")).toBe("allow");
    expect(limitedVerdict(watch, channels, "https://www.youtube.com/@3Blue1Brown")).toBe("allow");
  });

  it("covers a video from any other channel", () => {
    expect(limitedVerdict(watch, channels, "/@mrbeast")).toBe("block");
  });

  it("never shows a video before its channel is known", () => {
    expect(limitedVerdict(watch, channels, null)).toBe("pending");
    expect(limitedVerdict(watch, channels, "/watch?v=other")).toBe("pending");
  });

  it("shows the allowed channel's own pages and playlists", () => {
    expect(limitedVerdict("https://www.youtube.com/@3blue1brown/videos", channels, null)).toBe("allow");
    expect(limitedVerdict("https://www.youtube.com/playlist?list=PL1", channels, null)).toBe("allow");
  });

  it("covers the home page, search, feeds and other channels", () => {
    for (const url of [
      "https://www.youtube.com/",
      "https://www.youtube.com/results?search_query=x",
      "https://www.youtube.com/feed/subscriptions",
      "https://www.youtube.com/@mrbeast"
    ]) {
      expect(limitedVerdict(url, channels, null)).toBe("block");
    }
  });
});
