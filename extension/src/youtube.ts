/**
 * YouTube taming, the decisions. Pure, so they can be tested without a browser.
 *
 * What turns an intended hour into an evening is the next video being handed over:
 * recommendations, end screens, Shorts and autoplay. Inside a rule's window, when its
 * rule asks for it, those are taken away and the video you went for stays.
 */
import { toHost } from "./rules";

/** Whether a YouTube page on this host is tamed, given the plan's tamed patterns. */
export function isTamed(tamedWebsites: readonly string[], hostname: string): boolean {
  const host = hostname.toLowerCase();
  return tamedWebsites.some((pattern) => {
    const tamed = toHost(pattern);
    return tamed.length > 0 && (host === tamed || host.endsWith(`.${tamed}`));
  });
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
