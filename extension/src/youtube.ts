/**
 * YouTube taming, the decisions. Pure, so they can be tested without a browser.
 *
 * What turns an intended hour into an evening is the next video being handed over:
 * recommendations, end screens, Shorts and autoplay. Inside a rule's window, when its
 * rule asks for it, those are taken away and the video you went for stays.
 *
 * Outside the window, a rule can keep a few channels open instead of blocking YouTube
 * outright, for studying: the lectures stay and everything else is covered.
 */
import { toHost } from "./rules";

/** Whether a pattern covers a host: the host itself or any subdomain of it. */
function covers(pattern: string, hostname: string): boolean {
  const host = hostname.toLowerCase();
  const covered = toHost(pattern);
  return covered.length > 0 && (host === covered || host.endsWith(`.${covered}`));
}

/** Whether a YouTube page on this host is tamed, given the plan's tamed patterns. */
export function isTamed(tamedWebsites: readonly string[], hostname: string): boolean {
  return tamedWebsites.some((pattern) => covers(pattern, hostname));
}

/** A YouTube pattern blocked right now except for some channels. Matches the service's shape. */
export interface ChannelLimit {
  readonly pattern: string;
  /** Normalised by the service: "@handle" lowercased, or a "UC..." channel id as is. */
  readonly channels: readonly string[];
}

/**
 * The channels a page on this host may show, or null when the host is not limited.
 * Two limits covering one host both apply, so only channels both name survive.
 */
export function allowedChannels(limits: readonly ChannelLimit[], hostname: string): readonly string[] | null {
  let allowed: readonly string[] | null = null;
  for (const limit of limits) {
    if (!covers(limit.pattern, hostname)) continue;
    allowed = allowed === null ? limit.channels : allowed.filter((c) => limit.channels.includes(c));
  }
  return allowed;
}

/**
 * The channel a path belongs to, in the service's normalised form, or null when the
 * path is not a channel's. "/@3Blue1Brown/videos" is "@3blue1brown";
 * "/channel/UC.../videos" is the id.
 */
export function channelFromPath(pathname: string): string | null {
  const [first, second] = pathname.split("/").filter((s) => s.length > 0);
  if (!first) return null;

  if (first === "channel") return second && /^UC[A-Za-z0-9_-]{22}$/.test(second) ? second : null;

  let segment: string;
  try {
    segment = decodeURIComponent(first);
  } catch {
    return null;
  }
  return segment.startsWith("@") && segment.length > 1 ? segment.toLowerCase() : null;
}

/** What a limited page gets: shown, covered, or covered while its channel is not yet known. */
export type Verdict = "allow" | "block" | "pending";

/**
 * Whether a page may be shown while YouTube is limited to some channels.
 *
 * Only a channel's own pages, a video from one of those channels, and playlists are
 * shown. Everything that offers the next video, the home page, search, feeds and
 * other channels, is covered. A playlist is let through because the lectures are
 * often organised in one, and each video in it still has to pass on its own.
 *
 * @param ownerHref the link to the video's channel, as the watch page shows it, or
 *   null when the page has not drawn it yet. A video is never shown on a guess.
 */
export function limitedVerdict(url: string, channels: readonly string[], ownerHref: string | null): Verdict {
  let parsed: URL;
  try {
    parsed = new URL(url);
  } catch {
    return "block";
  }

  const path = parsed.pathname;

  if (path === "/watch") {
    if (ownerHref === null) return "pending";
    let owner: string | null;
    try {
      owner = channelFromPath(new URL(ownerHref, parsed.origin).pathname);
    } catch {
      owner = null;
    }
    if (owner === null) return "pending";
    return channels.includes(owner) ? "allow" : "block";
  }

  // Turned into a watch page by the content script, then judged as one.
  if (path.startsWith("/shorts/")) return "pending";

  if (path === "/playlist") return "allow";

  const channel = channelFromPath(path);
  return channel !== null && channels.includes(channel) ? "allow" : "block";
}

/** The address of a channel's page, for the cover to link to. */
export function channelUrl(channel: string): string {
  return channel.startsWith("@") ? `/${channel}` : `/channel/${channel}`;
}

/**
 * The ordinary watch page for a Short, or null when the URL is not a Short. A Short
 * opened as an ordinary video plays once and stops, instead of scrolling on forever.
 */
export function shortsToWatch(url: string): string | null {
  let parsed: URL;
  try {
    parsed = new URL(url);
  } catch {
    return null;
  }

  const match = /^\/shorts\/([A-Za-z0-9_-]+)/.exec(parsed.pathname);
  if (!match) return null;

  return `${parsed.origin}/watch?v=${match[1]}`;
}

/** Everything hidden while tamed. Desktop YouTube's element names. */
export const TAMED_CSS = `
#related,
ytd-watch-next-secondary-results-renderer,
.ytp-endscreen-content,
.html5-endscreen,
.ytp-ce-element,
ytd-reel-shelf-renderer,
ytd-rich-shelf-renderer[is-shorts],
ytd-rich-section-renderer:has(ytd-rich-shelf-renderer[is-shorts]),
ytd-guide-entry-renderer:has(a[title="Shorts"]),
ytd-mini-guide-entry-renderer[aria-label="Shorts"],
ytd-browse[page-subtype="home"] ytd-rich-grid-renderer {
  display: none !important;
}
`;

/**
 * Hidden as well while YouTube is limited to some channels: the ways out to the rest
 * of it. The sidebar, the search box and the suggestions over a paused video.
 */
export const LIMITED_CSS = `
#guide,
#guide-button,
ytd-mini-guide-renderer,
ytd-masthead #center,
ytd-masthead #voice-search-button,
.ytp-pause-overlay,
.ytp-videowall-still,
ytd-watch-flexy #secondary {
  display: none !important;
}
`;
