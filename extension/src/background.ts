/**
 * The extension service worker.
 *
 * Its whole job is to keep the browser's blocking rules matching what the service says
 * is blocked right now, and to prove it is alive. It holds no schedule logic: it asks
 * the service for the current plan, translates it, and applies it. The service decides;
 * the extension carries out.
 *
 * The check-in matters as much as the blocking. This extension is loaded from a
 * folder, so the browser does not stop it being removed or switched off. Instead,
 * when the check-ins stop, the service locks Edge down to the extensions page, so a
 * browser without this extension can do nothing but have it put back. A silent
 * extension is not a quiet failure.
 */
import { computeUpdate } from "./apply";
import { blockedPatternFor, blockPageUrl, buildRules, type EnforcementView } from "./rules";

// The service on loopback. The plan and heartbeat endpoints are loopback-only and
// carry nothing secret, so they need no token the extension could not hold anyway.
const SERVICE = "http://127.0.0.1:47810";
const PLAN_URL = `${SERVICE}/ext/plan`;
const HEARTBEAT_URL = `${SERVICE}/ext/heartbeat`;

// Opened by Edge the moment the extension is removed, so the lockdown starts at once
// rather than after the check-ins go stale.
const REMOVED_URL = `${SERVICE}/ext/removed`;

/**
 * Which managed browser this is, so removing the extension from Chrome locks Chrome
 * and not Edge. Read from the browser's brands, with the user-agent string as the
 * fallback; Edge marks itself in both, and anything else here is Chrome.
 */
function browserKey(): "edge" | "chrome" {
  const brands = (navigator as Navigator & { userAgentData?: { brands?: { brand: string }[] } }).userAgentData?.brands;
  if (brands?.some((b) => b.brand === "Microsoft Edge")) return "edge";
  return navigator.userAgent.includes("Edg/") ? "edge" : "chrome";
}

// The service treats 45 seconds without a check-in as the extension being gone.
const HEARTBEAT_MS = 10_000;

const SYNC_ALARM = "focus-tool-sync";
const SYNC_MINUTES = 0.5; // Thirty seconds, so a closed window takes effect promptly.

// A per-install id, random and persisted, so the service can match this extension's
// heartbeats to one browser without learning anything else about it.
async function installId(): Promise<string> {
  const stored = await chrome.storage.local.get("installId");
  if (typeof stored.installId === "string") return stored.installId;
  const id = crypto.randomUUID();
  await chrome.storage.local.set({ installId: id });
  return id;
}

async function currentDynamicRuleIds(): Promise<number[]> {
  const rules = await chrome.declarativeNetRequest.getDynamicRules();
  return rules.map((r) => r.id);
}

/** Fetches the plan and brings the dynamic rules in line with it. */
async function sync(): Promise<void> {
  let view: EnforcementView;
  try {
    const response = await fetch(PLAN_URL, { cache: "no-store" });
    if (!response.ok) return; // Leave existing rules in place; do not fail open.
    view = (await response.json()) as EnforcementView;
  } catch {
    // The service is unreachable. Keep whatever rules are already applied rather than
    // clearing them, so a stopped service does not unblock everything.
    return;
  }

  // Kept for the block page redirect, in session storage because the worker does
  // not live long enough to hold it in memory between navigations.
  await chrome.storage.session.set({ view });

  // In local storage, which the YouTube content script can read; session storage it
  // cannot. Written every sync, so a break starting or a window closing reaches the
  // page within one sync.
  await chrome.storage.local.set({
    tamedWebsites: view.tamedWebsites ?? [],
    channelLimits: view.channelLimitedWebsites ?? []
  });

  const desired = buildRules(view);
  const update = computeUpdate(await currentDynamicRuleIds(), desired);

  await chrome.declarativeNetRequest.updateDynamicRules({
    removeRuleIds: update.removeRuleIds,
    // The chrome type is structurally the same as DnrRule; cast at the boundary.
    addRules: update.addRules as unknown as chrome.declarativeNetRequest.Rule[]
  });
}

async function heartbeat(): Promise<void> {
  try {
    await fetch(HEARTBEAT_URL, {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ installId: await installId(), family: "chromium", browser: browserKey() })
    });
  } catch {
    // A missed heartbeat is self-correcting: the next one lands, and until then the
    // service simply has one fewer recent beat, which errs toward caution.
  }
}

async function tick(): Promise<void> {
  await sync();
  await heartbeat();
}

// Re-run on every lifecycle event a service worker gets, since it is not long-lived.
chrome.runtime.onInstalled.addListener(() => {
  void chrome.alarms.create(SYNC_ALARM, { periodInMinutes: SYNC_MINUTES });
  void tick();
});

void chrome.runtime.setUninstallURL(`${REMOVED_URL}?browser=${browserKey()}`);

// Check in every ten seconds for as long as the worker runs. Calling an extension API
// each time resets the browser's idle timer, which would otherwise stop the worker
// after thirty seconds; if it is stopped anyway, the alarm starts it again well within
// the service's 45 seconds.
setInterval(() => {
  void chrome.runtime.getPlatformInfo();
  void heartbeat();
}, HEARTBEAT_MS);
void heartbeat();

chrome.runtime.onStartup.addListener(() => void tick());

// Both ways a page gets blocked: by this extension's rules, or by Edge's own policy
// list, which holds the same sites so blocking survives the extension being off.
const BLOCKED_ERRORS = new Set(["net::ERR_BLOCKED_BY_CLIENT", "net::ERR_BLOCKED_BY_ADMINISTRATOR"]);

/**
 * Sends a blocked tab to the block page instead of the browser's error page.
 *
 * Done after the fact, from the navigation error, rather than with a redirect rule.
 * A redirect rule would need access to every site, and would never see a page Edge's
 * policy blocked first; this needs neither, and catches both.
 */
chrome.webNavigation.onErrorOccurred.addListener((details) => {
  if (details.frameId !== 0 || !BLOCKED_ERRORS.has(details.error)) return;

  void (async () => {
    const { view } = (await chrome.storage.session.get("view")) as { view?: EnforcementView };
    if (!view) return;

    const pattern = blockedPatternFor(view, details.url);
    if (!pattern) return;

    await chrome.tabs.update(details.tabId, {
      url: blockPageUrl(chrome.runtime.getURL("block-page.html"), pattern, details.url)
    });
  })();
});

chrome.alarms.onAlarm.addListener((alarm) => {
  if (alarm.name === SYNC_ALARM) void tick();
});
