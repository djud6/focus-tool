// @vitest-environment happy-dom
import { beforeEach, expect, it, vi } from "vitest";
import { readFileSync } from "node:fs";
import { loadBlockPage, openingText, buildBlockPageRules } from "../src/block-page";
beforeEach(() => { document.body.innerHTML = readFileSync("src/block-page.html", "utf8").split("<body>")[1].split("</body>")[0]; });
it("records only the rule pattern, then reads counts including the visit", async () => {
  const request = vi.fn<typeof fetch>()
    .mockResolvedValueOnce(new Response(JSON.stringify({ pattern: "*.youtube.com/*", tier: "scheduled", opensAtLocal: "2026-10-22T20:00:00" })))
    .mockResolvedValueOnce(new Response(JSON.stringify({ today: 6, thisWeek: 23, fourWeekMean: 31 })));
  await loadBlockPage(document, "?pattern=*.youtube.com%2F*&url=https://private.example/secret", request);
  expect(JSON.parse(request.mock.calls[0][1]!.body as string)).toEqual({ pattern: "*.youtube.com/*" });
  expect(request.mock.calls[1][0]).toContain("/ext/block-counts?pattern=");
  expect(document.getElementById("count-today")!.textContent).toBe("6");
  expect(document.getElementById("rule-pattern")!.textContent).toBe("*.youtube.com/*");
  expect(document.querySelector("button,a")).toBeNull();
});
it("states permanent blocks never open and expired boundaries are open now", () => {
  expect(openingText({ pattern: "x.com", tier: "permanent", opensAtLocal: "2099-01-01T06:00:00" })).toBe("Opens: never.");
  expect(openingText({ pattern: "x.com", tier: "blocked", opensAtLocal: null })).toBe("Opens: never.");
  expect(openingText({ pattern: "x.com", tier: "scheduled", opensAtLocal: "2020-01-01T06:00:00" })).toContain("open now");
});
it("keeps counts unknown and does not retry recording when offline", async () => {
  const request = vi.fn<typeof fetch>().mockRejectedValue(new Error("offline"));
  await loadBlockPage(document, "?pattern=youtube.com", request);
  expect(document.getElementById("count-today")!.textContent).toBe("—");
  expect(document.getElementById("record-status")!.textContent).toContain("could not confirm");
  expect(request.mock.calls.filter(call => call[1]?.method === "POST")).toHaveLength(1);
});
it("refuses missing patterns without making calls", async () => {
  const request = vi.fn<typeof fetch>();
  await loadBlockPage(document, "?url=https://private.example", request);
  expect(request).not.toHaveBeenCalled();
});
it("redirects main frames, retains embedded blocks and safe search with unique ids", () => {
  const view = { blockedWebsites: ["*.youtube.com/*"], safeSearchWebsites: ["duckduckgo.com"] };
  const rules = buildBlockPageRules(view, "chrome-extension://example/block-page.html");
  const block = rules.find(r => r.action.type === "block")!;
  const redirect = rules.find(r => r.condition.resourceTypes.includes("main_frame") && r.condition.requestDomains?.includes("youtube.com"))!;
  expect(block.condition.resourceTypes).toEqual(["sub_frame"]);
  expect(redirect.action).toEqual({ type: "redirect", redirect: { url: "chrome-extension://example/block-page.html?pattern=*.youtube.com%2F*" } });
  expect(rules.find(r => r.condition.regexFilter)?.priority).toBeLessThan(redirect.priority);
  expect(new Set(rules.map(r => r.id)).size).toBe(rules.length);
  expect(buildBlockPageRules(view, "chrome-extension://example/block-page.html")).toEqual(rules);
});
