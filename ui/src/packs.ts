/**
 * Block packs: "Social media" in one tap instead of typing ten domains.
 *
 * A pack is only a list. Turning one on writes ordinary entries through the
 * service's ordinary paths, so it gets no special powers:
 *
 * - "During focus blocks" adds the pack to the focus list. Adding and removing
 *   are both instant there, and neither touches a block that is already running.
 * - "Always" proposes a blocked rule per entry. That is a tightening, so it
 *   applies at once; taking it off later is a loosening and waits until morning,
 *   like any other rule.
 *
 * The catalog never changes rules after the fact. Edits ("keep WhatsApp Web")
 * are simply the rules or list entries the person leaves in place.
 */
import type { Focus, Rule } from "./api";

export type Pack = {
  id: string;
  name: string;
  description: string;
  sites: string[];
  apps: string[];
};

export const PACKS: Pack[] = [
  {
    id: "social",
    name: "Social media",
    description: "Instagram, TikTok, X, Snapchat, Reddit and more. Keeps WhatsApp Web.",
    sites: ["instagram.com", "tiktok.com", "x.com", "twitter.com", "facebook.com", "snapchat.com", "reddit.com", "threads.net", "pinterest.com", "tumblr.com"],
    apps: [],
  },
  {
    id: "video",
    name: "Video",
    description: "YouTube, Netflix, Twitch, Prime Video, Disney+ and more.",
    sites: ["youtube.com", "netflix.com", "twitch.tv", "primevideo.com", "disneyplus.com", "hulu.com", "max.com", "crunchyroll.com", "kick.com"],
    apps: [],
  },
  {
    id: "games",
    name: "Games",
    description: "Steam, Epic, Roblox, Riot and browser game sites.",
    sites: ["store.steampowered.com", "steamcommunity.com", "epicgames.com", "roblox.com", "poki.com", "crazygames.com", "miniclip.com", "coolmathgames.com", "itch.io"],
    apps: ["steam.exe", "epicgameslauncher.exe", "robloxplayerbeta.exe", "riotclientservices.exe", "battle.net.exe"],
  },
  {
    id: "news",
    name: "News",
    description: "News sites and aggregators.",
    sites: ["news.google.com", "bbc.com", "cnn.com", "nytimes.com", "theguardian.com", "foxnews.com", "news.ycombinator.com", "buzzfeed.com", "huffpost.com", "msn.com"],
    apps: [],
  },
  {
    id: "shopping",
    name: "Shopping",
    description: "Amazon, eBay, Shein, Temu and more.",
    sites: ["amazon.com", "ebay.com", "shein.com", "temu.com", "aliexpress.com", "etsy.com", "walmart.com", "target.com", "asos.com"],
    apps: [],
  },
];

export const entriesOf = (pack: Pack) => [...pack.sites, ...pack.apps];

export type PackState = "off" | "focus" | "always";

/**
 * Where a pack stands. "always" wins when every entry has an all-day rule; "focus"
 * when every entry is on the focus list. Anything less is "off" for display, with
 * the partial entries still listed in the rules and focus list.
 */
export function packState(pack: Pack, focus: Focus | null, rules: Rule[] | null): PackState {
  const entries = entriesOf(pack);
  const blocked = new Set((rules ?? []).filter(r => r.tier !== "scheduled").map(r => r.pattern.toLowerCase()));
  if (entries.every(e => blocked.has(e))) return "always";
  const listed = new Set(focus?.patterns ?? []);
  if (entries.every(e => listed.has(e))) return "focus";
  return "off";
}

/** The focus list with a pack added or removed. */
export function withPackOnList(focus: Focus, pack: Pack, on: boolean): string[] {
  const entries = new Set(entriesOf(pack));
  const rest = focus.patterns.filter(p => !entries.has(p));
  return on ? [...rest, ...entriesOf(pack)] : rest;
}

/**
 * The rule set with a blocked rule for every entry of the pack that has none.
 * Existing rules for the same target are left exactly as they are, so applying a
 * pack can only ever tighten.
 */
export function withPackAlways(rules: Rule[], pack: Pack, now = new Date()): Rule[] {
  const existing = new Set(rules.map(r => r.pattern.toLowerCase()));
  const added: Rule[] = entriesOf(pack)
    .filter(e => !existing.has(e))
    .map(e => ({
      id: `pack-${pack.id}-${e}`,
      kind: e.endsWith(".exe") ? "application" : "website",
      pattern: e,
      tier: "blocked",
      windows: [],
      safeSearch: false,
      tameYouTube: false,
      budgetMinutes: null,
      createdAtUtc: now.toISOString(),
    }));
  return [...rules, ...added];
}

/** The rule set without the pack's all-day rules. A loosening: it waits until morning. */
export function withoutPackAlways(rules: Rule[], pack: Pack): Rule[] {
  const entries = new Set(entriesOf(pack));
  return rules.filter(r => !(r.tier === "blocked" && entries.has(r.pattern.toLowerCase())));
}

/** "Social media and Video", from the focus list, for the pre-start disclosure. */
export function describeList(patterns: string[]): string {
  const set = new Set(patterns);
  const named = PACKS.filter(p => entriesOf(p).every(e => set.has(e)));
  const covered = new Set(named.flatMap(entriesOf));
  const loose = patterns.filter(p => !covered.has(p));
  const parts = [...named.map(p => p.name), ...loose.slice(0, 3)];
  if (loose.length > 3) parts.push(`${loose.length - 3} more`);
  if (parts.length === 0) return "Nothing";
  return parts.length === 1 ? parts[0] : `${parts.slice(0, -1).join(", ")} and ${parts[parts.length - 1]}`;
}
