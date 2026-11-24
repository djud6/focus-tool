/**
 * YouTube taming and channel limits, applied to the page. See youtube.ts for what and why.
 *
 * The background keeps the plan's tamed patterns and channel limits in local storage;
 * this reads them, and follows changes, so a window opening or a break starting takes
 * effect without a reload. Neither tamed nor limited, it does nothing at all.
 */
import {
  allowedChannels,
  type ChannelLimit,
  channelUrl,
  isTamed,
  LIMITED_CSS,
  limitedVerdict,
  shortsToWatch,
  TAMED_CSS,
  type Verdict
} from "./youtube";

const STYLE_ID = "focus-tool-tamed";
const COVER_ID = "focus-tool-limited";
let tamed = false;
let channels: readonly string[] | null = null;
let covered = false;

function setStyle(css: string | null): void {
  let style = document.getElementById(STYLE_ID);
  if (css === null) {
    style?.remove();
    return;
  }

  if (!style) {
    style = document.createElement("style");
    style.id = STYLE_ID;
    (document.head ?? document.documentElement).append(style);
  }
  if (style.textContent !== css) style.textContent = css;
}

/**
 * The link to the current video's channel, or null while the watch page has not drawn
 * it for this video yet. YouTube navigates without reloading, so the previous video's
 * owner can linger for a moment; the player's video id says whether it has caught up.
 */
function ownerHref(): string | null {
  const flexy = document.querySelector("ytd-watch-flexy");
  const shown = flexy?.getAttribute("video-id");
  if (shown && shown !== new URL(location.href).searchParams.get("v")) return null;

  return document
    .querySelector("ytd-watch-metadata ytd-video-owner-renderer a[href]")
    ?.getAttribute("href") ?? null;
}

/**
 * Covers the page, or uncovers it. Built from elements rather than markup, because
 * YouTube enforces Trusted Types and refuses assigned HTML.
 */
function cover(verdict: Verdict): void {
  const existing = document.getElementById(COVER_ID);
  covered = verdict !== "allow";

  if (!covered) {
    existing?.remove();
    return;
  }

  if (existing?.dataset.verdict === verdict) return;
  existing?.remove();

  const panel = document.createElement("div");
  panel.id = COVER_ID;
  panel.dataset.verdict = verdict;
  panel.style.cssText =
    "position:fixed;inset:0;z-index:2147483647;display:flex;flex-direction:column;align-items:center;" +
    "justify-content:center;gap:12px;background:#0f0f0f;color:#f1f1f1;font:16px/1.5 system-ui,sans-serif;" +
    "text-align:center;padding:16px;";

  const heading = document.createElement("p");
  heading.style.cssText = "margin:0;font-size:20px;";
  heading.textContent = verdict === "pending" ? "Checking the channel…" : "YouTube is limited to a few channels right now.";
  panel.append(heading);

  if (verdict === "block" && channels) {
    const list = document.createElement("p");
    list.style.cssText = "margin:0;display:flex;flex-wrap:wrap;gap:8px 16px;justify-content:center;";
    for (const channel of channels) {
      const link = document.createElement("a");
      link.href = channelUrl(channel);
      link.textContent = channel;
      link.style.cssText = "color:#3ea6ff;";
      list.append(link);
    }
    panel.append(list);
  }

  document.documentElement.append(panel);
}

function pauseAll(): void {
  document.querySelectorAll("video").forEach((video) => video.pause());
}

function apply(): void {
  const limited = channels !== null;

  if (!tamed && !limited) {
    setStyle(null);
    cover("allow");
    return;
  }

  setStyle(limited ? TAMED_CSS + LIMITED_CSS : TAMED_CSS);

  const watch = shortsToWatch(location.href);
  if (watch) location.replace(watch);

  // Autoplay is a toggle in the player; switch it off whenever it is found on.
  const autoplay = document.querySelector<HTMLElement>('.ytp-autonav-toggle-button[aria-checked="true"]');
  autoplay?.click();

  cover(channels !== null ? limitedVerdict(location.href, channels, ownerHref()) : "allow");
  if (covered) pauseAll();
}

async function load(): Promise<void> {
  const stored = (await chrome.storage.local.get(["tamedWebsites", "channelLimits"])) as {
    tamedWebsites?: string[];
    channelLimits?: ChannelLimit[];
  };
  tamed = isTamed(stored.tamedWebsites ?? [], location.hostname);
  channels = allowedChannels(stored.channelLimits ?? [], location.hostname);
  apply();
}

chrome.storage.onChanged.addListener((changes, area) => {
  if (area === "local" && ("tamedWebsites" in changes || "channelLimits" in changes)) void load();
});

// A covered video must not play behind the cover, whatever starts it.
document.addEventListener("play", (event) => {
  if (covered) (event.target as HTMLMediaElement).pause();
}, true);

// YouTube navigates without reloading, and builds the player late, so check again on
// its own navigation event and twice a second, so a video from another channel is
// covered almost as soon as its channel shows.
document.addEventListener("yt-navigate-finish", apply);
setInterval(apply, 500);

void load();
