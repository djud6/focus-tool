/**
 * The permanent adult blocklist: parsing upstream lists and packing them into
 * static declarativeNetRequest rulesets. Pure, so every step is tested with no
 * browser and no network.
 *
 * Static rulesets rather than the dynamic rules the plan uses, for two reasons.
 * They ship inside the extension, so the block holds even when the service is
 * stopped, killed, or has never started; nothing at runtime can remove them. And
 * the dynamic rule budget is far too small for hundreds of thousands of domains,
 * while one static rule may carry many domains in its requestDomains list.
 */

/** Every resource type. A static adult rule blocks embeds and media, not only page loads. */
export const ALL_RESOURCE_TYPES = [
  "main_frame",
  "sub_frame",
  "stylesheet",
  "script",
  "image",
  "font",
  "object",
  "xmlhttprequest",
  "ping",
  "csp_report",
  "media",
  "websocket",
  "webtransport",
  "webbundle",
  "other"
] as const;

/** Above the dynamic rules, so nothing the plan does can outrank the permanent list. */
export const PERMANENT_PRIORITY = 1000;

const HOSTNAME = /^(?=.{1,253}$)(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z0-9-]{2,63}$/;

/**
 * One line of an upstream list to a bare domain, or null.
 *
 * Accepts the formats the sources actually use: plain domains, wildcard domains
 * ("*.example.com"), hosts-file lines ("0.0.0.0 example.com"), and adblock
 * domain rules ("||example.com^"). Comments, blank lines, IP addresses and
 * anything that is not a valid lower-case ASCII hostname are dropped rather
 * than guessed at, because the browser rejects the whole ruleset over one
 * malformed domain.
 */
export function normaliseDomain(line: string): string | null {
  let value = line.trim().toLowerCase();
  if (value === "" || value.startsWith("#") || value.startsWith("!")) return null;

  const hash = value.indexOf("#");
  if (hash >= 0) value = value.slice(0, hash).trim();

  // Hosts-file format: the address first, then the host.
  const parts = value.split(/\s+/);
  if (parts.length >= 2 && /^(0\.0\.0\.0|127\.0\.0\.1|::1?)$/.test(parts[0])) value = parts[1];
  else if (parts.length !== 1) return null;

  value = value.replace(/^\|\|/, "").replace(/\^$/, "").replace(/^\*\./, "").replace(/^\./, "").replace(/\.$/, "");

  if (value === "localhost" || /^\d+(\.\d+){3}$/.test(value)) return null;
  return HOSTNAME.test(value) ? value : null;
}

/** Every valid domain in a list's text. */
export function parseList(text: string): string[] {
  const out: string[] = [];
  for (const line of text.split(/\r?\n/)) {
    const domain = normaliseDomain(line);
    if (domain) out.push(domain);
  }
  return out;
}

/**
 * Deduplicates and drops any domain whose parent is already listed.
 *
 * requestDomains matches a domain and all its subdomains, so "cdn.example.com" is
 * redundant beside "example.com". Removing it shrinks the ruleset without
 * changing a single request's outcome. Sorted, so the output is stable and a
 * list update diffs line by line.
 */
export function collapse(domains: Iterable<string>): string[] {
  const set = new Set(domains);
  const kept: string[] = [];

  for (const domain of set) {
    let covered = false;
    let dot = domain.indexOf(".");
    while (dot >= 0) {
      const parent = domain.slice(dot + 1);
      if (parent.includes(".") && set.has(parent)) {
        covered = true;
        break;
      }
      dot = domain.indexOf(".", dot + 1);
    }
    if (!covered) kept.push(domain);
  }

  return kept.sort();
}

/**
 * Reads the Public Suffix List into the set of suffixes.
 *
 * Wildcard and exception markers are stripped to the suffix they sit on, which
 * errs toward treating more names as suffixes. That direction only ever keeps a
 * domain's individual children listed instead of blocking the whole suffix.
 */
export function parsePublicSuffixes(text: string): Set<string> {
  const out = new Set<string>();
  for (const raw of text.split(/\r?\n/)) {
    const line = raw.trim().toLowerCase();
    if (line === "" || line.startsWith("//")) continue;
    const suffix = line.replace(/^[!*]\.?/, "");
    if (suffix !== "") out.add(suffix);
  }
  return out;
}

/**
 * Drops any entry that is itself a public suffix.
 *
 * A listed domain blocks everything beneath it. Upstream lists occasionally
 * carry a suffix such as a website builder's shared domain, which would block
 * every site hosted there. Run before collapse, so the specific children of a
 * suffix survive as individual entries rather than being folded into it.
 */
export function removePublicSuffixes(
  domains: Iterable<string>,
  suffixes: ReadonlySet<string>
): { kept: string[]; removed: string[] } {
  const kept: string[] = [];
  const removed: string[] = [];
  for (const domain of domains) (suffixes.has(domain) ? removed : kept).push(domain);
  return { kept, removed };
}

/**
 * Removes excluded domains and everything beneath them.
 *
 * Exclusions are for reviewed false positives only. They are a file in the
 * repository, changed deliberately and committed, never something the running
 * product can do.
 */
export function applyExclusions(domains: readonly string[], exclusions: readonly string[]): string[] {
  if (exclusions.length === 0) return [...domains];
  const excluded = new Set(exclusions);
  return domains.filter((domain) => {
    if (excluded.has(domain)) return false;
    for (let dot = domain.indexOf("."); dot >= 0; dot = domain.indexOf(".", dot + 1)) {
      if (excluded.has(domain.slice(dot + 1))) return false;
    }
    return true;
  });
}

export interface StaticRule {
  readonly id: number;
  readonly priority: number;
  readonly action: { readonly type: "block" };
  readonly condition: {
    readonly requestDomains: readonly string[];
    readonly resourceTypes: readonly string[];
  };
}

export interface Ruleset {
  readonly id: string;
  readonly path: string;
  readonly rules: readonly StaticRule[];
}

/**
 * Packs domains into rulesets of block rules.
 *
 * Each rule carries up to `domainsPerRule` domains and each ruleset up to
 * `rulesPerSet` rules. The browsers guarantee at least 30,000 static rules and 50
 * enabled rulesets per extension; the defaults keep a list of a million domains
 * to 20 rulesets of 10 rules, far inside both.
 */
export function toRulesets(
  domains: readonly string[],
  { domainsPerRule = 5_000, rulesPerSet = 10, prefix = "adult" } = {}
): Ruleset[] {
  const rulesets: Ruleset[] = [];
  const perSet = domainsPerRule * rulesPerSet;

  for (let start = 0; start < domains.length; start += perSet) {
    const slice = domains.slice(start, start + perSet);
    const rules: StaticRule[] = [];

    for (let offset = 0; offset < slice.length; offset += domainsPerRule) {
      rules.push({
        id: rules.length + 1,
        priority: PERMANENT_PRIORITY,
        action: { type: "block" },
        condition: {
          requestDomains: slice.slice(offset, offset + domainsPerRule),
          resourceTypes: [...ALL_RESOURCE_TYPES]
        }
      });
    }

    const n = rulesets.length + 1;
    rulesets.push({ id: `${prefix}_${n}`, path: `rulesets/${prefix}-${n}.json`, rules });
  }

  return rulesets;
}
