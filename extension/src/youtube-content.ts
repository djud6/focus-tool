/**
 * YouTube taming, applied to the page. See youtube.ts for what and why.
 *
 * The background keeps the plan's tamed patterns in local storage; this reads them,
 * and follows changes, so a window opening or a break starting takes effect without
 * a reload. Untamed, it does nothing at all.
 */
import { isTamed, shortsToWatch, TAMED_CSS } from "./youtube";

const STYLE_ID = "focus-tool-tamed";
let tamed = false;

function apply(): void {
  const existing = document.getElementById(STYLE_ID);

  if (!tamed) {
    existing?.remove();
    return;
  }

  if (!existing) {
    const style = document.createElement("style");
    style.id = STYLE_ID;
    style.textContent = TAMED_CSS;
    (document.head ?? document.documentElement).append(style);
  }

  const watch = shortsToWatch(location.href);
  if (watch) location.replace(watch);

  // Autoplay is a toggle in the player; switch it off whenever it is found on.
  const autoplay = document.querySelector<HTMLElement>('.ytp-autonav-toggle-button[aria-checked="true"]');
  autoplay?.click();
}

async function load(): Promise<void> {
  const { tamedWebsites } = (await chrome.storage.local.get("tamedWebsites")) as { tamedWebsites?: string[] };
  tamed = isTamed(tamedWebsites ?? [], location.hostname);
  apply();
}

chrome.storage.onChanged.addListener((changes, area) => {
  if (area === "local" && "tamedWebsites" in changes) void load();
});

// YouTube navigates without reloading, and builds the player late, so check again on
// its own navigation event and every couple of seconds.
document.addEventListener("yt-navigate-finish", apply);
setInterval(apply, 2000);

void load();
