/**
 * Turns the enforcement plan into browser blocking rules. Pure, so the exact rules
 * the browser will be given can be asserted in tests with no browser present.
 *
 * The service computes what is blocked right now; this only translates that into the
 * declarativeNetRequest shapes the browser understands. Keeping the decision on the
 * service side and the translation here means the extension holds no schedule logic of
 * its own to get out of step with the service.
 */

/** The slice of the enforcement plan the extension needs. Matches the service's shape. */
export interface EnforcementView {
  /** Host patterns blocked right now. */
  readonly blockedWebsites: readonly string[];
  /** Host patterns whose safe search is pinned right now. */
  readonly safeSearchWebsites: readonly string[];
  /** Host patterns whose rule tames YouTube right now. Absent from older services. */
  readonly tamedWebsites?: readonly string[];
  /** YouTube patterns blocked right now except for some channels. Absent from older services. */
  readonly channelLimitedWebsites?: readonly { readonly pattern: string; readonly channels: readonly string[] }[];
}

/** A declarativeNetRequest rule, the subset of the type we produce. */
export interface DnrRule {
  readonly id: number;
  readonly priority: number;
  readonly action:
    | { readonly type: "block" }
    | { readonly type: "redirect"; readonly redirect: { readonly regexSubstitution?: string; readonly url?: string } };
  readonly condition: {
    readonly requestDomains?: readonly string[];
    readonly regexFilter?: string;
    readonly resourceTypes: readonly string[];
  };
}

// Priorities. A safe-search redirect must beat nothing and a block must beat a
// redirect, so a blocked search engine is blocked rather than redirected.
const BLOCK_PRIORITY = 100;
const REDIRECT_PRIORITY = 50;

const DOCUMENT_TYPES = ["main_frame", "sub_frame"] as const;

/**
 * A bare registrable host from a pattern. The plan already normalises patterns, so
 * this strips any scheme, path, or leading wildcard and returns the host to match on.
 */
export function toHost(pattern: string): string {
  let host = pattern.trim().toLowerCase();
  const scheme = host.indexOf("://");
  if (scheme >= 0) host = host.slice(scheme + 3);
  const slash = host.indexOf("/");
  if (slash >= 0) host = host.slice(0, slash);
  return host.replace(/^\*\./, "").replace(/^\*/, "");
}

/**
 * Builds the full dynamic rule set for a plan.
 *
 * Ids are assigned in a stable order so the same plan always yields the same rules,
 * which lets a caller replace the whole set each cycle without churn. Block rules come
 * first and keep the low ids; redirects follow.
 */
export function buildRules(view: EnforcementView): DnrRule[] {
  const rules: DnrRule[] = [];
  let id = 1;

  // Blocking a host also blocks its subdomains, which is what requestDomains does.
  const blockedHosts = unique(view.blockedWebsites.map(toHost)).filter((h) => h.length > 0);
  for (const host of blockedHosts) {
    rules.push({
      id: id++,
      priority: BLOCK_PRIORITY,
      action: { type: "block" },
      condition: { requestDomains: [host], resourceTypes: [...DOCUMENT_TYPES] }
    });
  }

  // Safe search. Google and Bing also have a policy backstop, but DuckDuckGo has no
  // policy or DNS lever at all, so the extension is the only thing that can pin it.
  const safeHosts = new Set(unique(view.safeSearchWebsites.map(toHost)));
  for (const host of safeHosts) {
    const redirect = safeSearchRedirect(host);
    if (redirect) rules.push({ ...redirect, id: id++ });
  }

  return rules;
}

/** The safe-search redirect for a host, or null if that host has no in-URL mechanism. */
function safeSearchRedirect(host: string): Omit<DnrRule, "id"> | null {
  // DuckDuckGo safe search is the kp query parameter. Append kp=1 when it is absent.
  if (host.endsWith("duckduckgo.com")) {
    return {
      priority: REDIRECT_PRIORITY,
      action: {
        type: "redirect",
        // Only rewrite when kp is not already present, so the redirect does not loop.
        redirect: { regexSubstitution: "\\0&kp=1" }
      },
      condition: {
        regexFilter: "^https://duckduckgo\\.com/\\?(?!.*[?&]kp=)[^#]*",
        resourceTypes: [...DOCUMENT_TYPES]
      }
    };
  }

  // Google and Bing are covered by the ForceSafeSearch browser policy, so the
  // extension does not duplicate them. Returning null keeps the rule set minimal.
  return null;
}

function unique(values: readonly string[]): string[] {
  return [...new Set(values)];
}

/**
 * The blocked pattern a URL fell under, or null when none of the plan's patterns
 * covers it. Matched the way the rules block: the pattern's host and every subdomain.
 *
 * Used to send a blocked tab to the block page, which needs the service's pattern to
 * say which rule it was. A URL no plan pattern covers, such as one on the static adult
 * list, gets null and is left on the browser's own error page.
 */
export function blockedPatternFor(view: EnforcementView, url: string): string | null {
  let host: string;
  try {
    host = new URL(url).hostname.toLowerCase();
  } catch {
    return null;
  }

  for (const pattern of view.blockedWebsites) {
    const blocked = toHost(pattern);
    if (blocked.length > 0 && (host === blocked || host.endsWith(`.${blocked}`))) return pattern;
  }

  return null;
}

/**
 * The block page's address. The original URL rides along for the page to show, and
 * stays in the browser: the page sends the service the pattern, never the URL.
 */
export function blockPageUrl(base: string, pattern: string, url: string): string {
  return `${base}?pattern=${encodeURIComponent(pattern)}&url=${encodeURIComponent(url)}`;
}
