/**
 * The Reddit adult-content filter, wired to a page.
 *
 * Takes the window and a fetch function rather than reaching for globals, so the
 * whole flow runs under a simulated DOM in tests. The content script entry does
 * nothing but call start() with the real ones.
 *
 * Two jobs:
 *
 * 1. Pages. A subreddit, post or profile that is adult is replaced by a block
 *    notice. The page is hidden from the first paint until it is cleared, so
 *    there is no flash of what is being blocked.
 *
 * 2. Feeds. Every post element is hidden until it is cleared, one batched
 *    request per hundred posts, and an adult post simply never appears.
 *
 * Reddit is a single-page app, so navigation does not reload this script. The
 * address is watched and every change is judged afresh.
 */
import {
  batches,
  looksAdult,
  parseRedditBody,
  postFullname,
  postVerdicts,
  postsInfoPath,
  redditTarget,
  subredditAboutPath,
  subredditVerdict,
  userAboutPath,
  userVerdict,
  type RedditTarget,
  type Verdict
} from "./reddit";

type Fetcher = (path: string) => Promise<{ status: number; contentType: string | null; text: string }>;

/** Post elements across Reddit's front ends. Hidden until each is cleared. */
export const POST_SELECTOR = [
  "shreddit-post",
  "div.thing.link",
  "search-telemetry-tracker[data-testid='search-sdui-post']",
  "[data-testid='search-post-unit']",
  "[data-testid='post-container']"
].join(",");

const STATE = "data-focus-tool";
const PAGE_STATE = "data-focus-tool-page";
const OVERLAY_ID = "focus-tool-reddit-block";

const STYLE = `
${POST_SELECTOR.split(",").map((s) => `${s}:not([${STATE}="safe"])`).join(",\n")} {
  display: none !important;
}
html[${PAGE_STATE}="pending"] body { visibility: hidden !important; }
html[${PAGE_STATE}="blocked"] body { display: none !important; }
#${OVERLAY_ID} {
  position: fixed; inset: 0; z-index: 2147483647;
  display: flex; align-items: center; justify-content: center; padding: 24px;
  background: #16171a; color: #d8d9dc;
  font: 14px/1.6 ui-monospace, "Cascadia Mono", Consolas, monospace; text-align: center;
}
#${OVERLAY_ID} b { display: block; color: #f0f0f2; letter-spacing: .18em; font-size: 12px; margin-bottom: 8px; }
`;

/** How long to watch the page's own markers when Reddit refuses the data check. */
export const MARKER_WATCH_MS = 1500;

export interface FilterHandle {
  /** Resolves when the current page's verdict has been applied. For tests. */
  settled(): Promise<void>;
  /** Stops observing. The content script never calls it; tests do. */
  stop(): void;
}

export function start(win: Window & typeof globalThis, fetcher: Fetcher): FilterHandle {
  const doc = win.document;
  const cache = new Map<string, Verdict>();
  let current = "";
  let pageCheck: Promise<void> = Promise.resolve();
  let generation = 0;

  injectStyle(doc);

  // ---- pages -------------------------------------------------------------

  async function check(path: string, read: (status: number, body: unknown | null) => Verdict): Promise<Verdict> {
    const hit = cache.get(path);
    if (hit && hit !== "unavailable") return hit;
    try {
      const response = await fetcher(path);
      const verdict = read(response.status, parseRedditBody(response.contentType, response.text));
      cache.set(path, verdict);
      return verdict;
    } catch {
      return "unavailable";
    }
  }

  async function judgePage(target: RedditTarget): Promise<"adult" | "safe"> {
    if (target.kind === "listing") return "safe";
    if (target.kind === "subreddit" && target.names.some((n) => n.toLowerCase() === "randnsfw")) return "adult";

    const checks: Promise<Verdict>[] = [];
    if (target.kind === "subreddit") {
      for (const name of target.names) checks.push(check(subredditAboutPath(name), subredditVerdict));
    } else if (target.kind === "user") {
      checks.push(check(userAboutPath(target.name), userVerdict));
    } else {
      if (target.subreddit) checks.push(check(subredditAboutPath(target.subreddit), subredditVerdict));
      const fullname = `t3_${target.id}`;
      checks.push(
        check(postsInfoPath([fullname]), (s, b) => postVerdicts(s, b, [fullname]).get(fullname) ?? "unknown")
      );
    }

    const verdicts = await Promise.all(checks);
    if (verdicts.some((v) => v === "adult" || v === "unknown")) return "adult";
    if (verdicts.every((v) => v === "safe")) return "safe";

    // Reddit refused at least one check and nothing it did answer was adult.
    // The page's own markers are all that is left to go on.
    await waitForMarkers(doc, MARKER_WATCH_MS);
    return pageHasAdultMarkers(doc) ? "adult" : "safe";
  }

  function onNavigate() {
    const href = win.location.href;
    if (href === current) return;
    current = href;
    const mine = ++generation;

    removeOverlay(doc);
    const target = redditTarget(new URL(href));
    if (!target || target.kind === "listing") {
      doc.documentElement.removeAttribute(PAGE_STATE);
      pageCheck = Promise.resolve();
      return;
    }

    doc.documentElement.setAttribute(PAGE_STATE, "pending");
    pageCheck = judgePage(target).then((verdict) => {
      if (mine !== generation) return; // Navigated away while checking.
      if (verdict === "adult") block(win);
      else doc.documentElement.removeAttribute(PAGE_STATE);
    });
  }

  // ---- feeds -------------------------------------------------------------

  const queued = new Map<string, Element[]>();
  let flushing: Promise<void> | null = null;

  function scan(root: Element | Document) {
    const found: Element[] = [];
    if (root instanceof win.Element && root.matches(POST_SELECTOR)) found.push(root);
    root.querySelectorAll(POST_SELECTOR).forEach((el) => found.push(el));

    for (const el of found) {
      if (el.hasAttribute(STATE)) continue;

      if (looksAdult(el) || el.querySelector("[nsfw],[is-nsfw],[data-nsfw='true'],.over18")) {
        el.setAttribute(STATE, "adult");
        continue;
      }

      const fullname = postFullname({
        id: el.getAttribute("id"),
        dataFullname: el.getAttribute("data-fullname"),
        postId: el.getAttribute("post-id") ?? el.getAttribute("data-post-id"),
        permalink:
          el.getAttribute("permalink") ??
          el.getAttribute("data-permalink") ??
          el.querySelector("a[href*='/comments/']")?.getAttribute("href") ??
          null
      });

      // Nothing to look up and no marker: there is no way to say more about it.
      if (!fullname) {
        el.setAttribute(STATE, "safe");
        continue;
      }

      const known = cache.get(fullname);
      if (known === "safe" || known === "adult") {
        el.setAttribute(STATE, known);
        continue;
      }

      el.setAttribute(STATE, "pending");
      queued.set(fullname, [...(queued.get(fullname) ?? []), el]);
    }

    if (queued.size > 0 && !flushing) {
      flushing = Promise.resolve().then(flush).finally(() => {
        flushing = null;
        if (queued.size > 0) scan(doc);
      });
    }
  }

  async function flush() {
    const pending = new Map(queued);
    queued.clear();

    for (const ids of batches([...pending.keys()])) {
      let verdicts: Map<string, Verdict>;
      try {
        const response = await fetcher(postsInfoPath(ids));
        verdicts = postVerdicts(response.status, parseRedditBody(response.contentType, response.text), ids);
      } catch {
        verdicts = new Map(ids.map((id) => [id, "unavailable" as Verdict]));
      }

      for (const id of ids) {
        const verdict = verdicts.get(id) ?? "unknown";
        // Refused: the element already passed the marker check, so it is shown.
        const shown = verdict === "safe" || verdict === "unavailable";
        if (verdict === "safe" || verdict === "adult" || verdict === "unknown") {
          cache.set(id, verdict === "safe" ? "safe" : "adult");
        }
        for (const el of pending.get(id) ?? []) el.setAttribute(STATE, shown ? "safe" : "adult");
      }
    }
  }

  // ---- wiring ------------------------------------------------------------

  const observer = new win.MutationObserver((mutations) => {
    for (const mutation of mutations) {
      mutation.addedNodes.forEach((node) => {
        if (node instanceof win.Element) scan(node);
      });
      // A marker added to an element already shown, as Reddit's hydration does.
      if (mutation.type === "attributes" && mutation.target instanceof win.Element) {
        const el = mutation.target;
        if (el.matches(POST_SELECTOR) && el.getAttribute(STATE) === "safe" && looksAdult(el)) {
          el.setAttribute(STATE, "adult");
        }
      }
    }
    if (doc.documentElement.getAttribute(PAGE_STATE) !== "blocked") pauseHiddenMedia(doc);
  });

  observer.observe(doc.documentElement, {
    childList: true,
    subtree: true,
    attributes: true,
    attributeFilter: ["nsfw", "is-nsfw", "data-nsfw", "class"]
  });

  onNavigate();
  scan(doc);
  win.addEventListener("popstate", onNavigate);
  const poll = win.setInterval(onNavigate, 250);

  return {
    settled: async () => {
      await pageCheck;
      while (flushing) await flushing;
    },
    stop: () => {
      observer.disconnect();
      win.clearInterval(poll);
      win.removeEventListener("popstate", onNavigate);
    }
  };
}

function injectStyle(doc: Document) {
  const style = doc.createElement("style");
  style.textContent = STYLE;
  (doc.head ?? doc.documentElement).appendChild(style);
}

function block(win: Window & typeof globalThis) {
  const doc = win.document;
  doc.documentElement.setAttribute(PAGE_STATE, "blocked");
  for (const media of Array.from(doc.querySelectorAll("video, audio"))) (media as HTMLMediaElement).pause?.();

  if (doc.getElementById(OVERLAY_ID)) return;
  const overlay = doc.createElement("div");
  overlay.id = OVERLAY_ID;
  overlay.setAttribute("role", "alert");
  const inner = doc.createElement("div");
  const title = doc.createElement("b");
  title.textContent = "BLOCKED PERMANENTLY";
  const text = doc.createElement("span");
  text.textContent = "Adult content on Reddit is never available.";
  inner.append(title, text);
  overlay.append(inner);
  doc.documentElement.appendChild(overlay);
}

function removeOverlay(doc: Document) {
  doc.getElementById(OVERLAY_ID)?.remove();
}

function pauseHiddenMedia(doc: Document) {
  for (const media of Array.from(doc.querySelectorAll(`[${STATE}="adult"] video, [${STATE}="adult"] audio`))) {
    (media as HTMLMediaElement).pause?.();
  }
}

/**
 * Page-level adult markers: an adult-content gate, or an adult flag on the
 * page's own header or post.
 *
 * Gate elements are recognised by name, since Reddit's are custom elements
 * whose tag names include "nsfw". Only hyphenated tags are inspected, which is
 * every custom element and none of the ordinary ones.
 */
export function pageHasAdultMarkers(doc: Document): boolean {
  if (doc.body?.classList.contains("over18")) return true;

  for (const el of Array.from(doc.getElementsByTagName("*"))) {
    const tag = el.tagName.toLowerCase();
    if (!tag.includes("-")) continue;
    if (tag.includes("nsfw")) return true;
    if ((tag === "shreddit-subreddit-header" || tag === "shreddit-post" || tag === "shreddit-profile-header") && looksAdult(el)) {
      return true;
    }
  }
  return false;
}

/** Resolves once a marker appears or the time runs out, checking every 200ms. */
function waitForMarkers(doc: Document, ms: number): Promise<void> {
  const view = doc.defaultView!;
  return new Promise((resolve) => {
    const deadline = Date.now() + ms;
    const tick = () => {
      if (pageHasAdultMarkers(doc) || Date.now() >= deadline) resolve();
      else view.setTimeout(tick, 200);
    };
    tick();
  });
}
