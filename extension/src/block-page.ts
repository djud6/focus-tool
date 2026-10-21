/** The service receives only its own rule pattern, never the visited address. */
const SERVICE = "http://127.0.0.1:47810";
type BlockedPage = { pattern: string; tier: "scheduled" | "blocked" | "permanent"; opensAtLocal: string | null };
type BlockCounts = { today: number; thisWeek: number; fourWeekMean: number };

export function openingText(page: BlockedPage, now = new Date()): string {
  if (page.tier === "permanent" || page.opensAtLocal === null) return "Opens: never.";
  const opening = new Date(page.opensAtLocal);
  if (!Number.isFinite(opening.getTime())) return "Opening time unavailable.";
  if (opening <= now) return "The scheduled window is open now.";
  return `Opens ${opening.toLocaleString(undefined, { weekday: "short", month: "short", day: "numeric", hour: "2-digit", minute: "2-digit" })}.`;
}

export async function loadBlockPage(doc: Document, query: string, request: typeof fetch = fetch): Promise<void> {
  const put = (id: string, value: string) => { const el = doc.getElementById(id); if (el) el.textContent = value; };
  const pattern = new URLSearchParams(query).get("pattern");
  const address = new URLSearchParams(query).get("url");
  if (address) {
    try {
      const parsed = new URL(address);
      if (["http:", "https:"].includes(parsed.protocol)) {
        put("blocked-address", address);
        const field = doc.getElementById("blocked-address");
        if (field) field.hidden = false;
      }
    } catch { /* A malformed query never becomes a link or a network request. */ }
  }
  if (!pattern || !pattern.trim() || pattern.length > 2048) {
    put("record-status", "Rule details unavailable. The page remains closed.");
    return;
  }
  put("rule-pattern", pattern);
  try {
    const response = await request(`${SERVICE}/ext/blocked`, {
      method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ pattern }),
      signal: AbortSignal.timeout(5000),
    });
    if (!response.ok) throw new Error("Block recording unavailable");
    const page = await response.json() as BlockedPage;
    if (page.pattern !== pattern || !["scheduled", "blocked", "permanent"].includes(page.tier) || !(page.opensAtLocal === null || typeof page.opensAtLocal === "string")) throw new Error("Invalid rule details");
    put("rule-state", `CLOSED · ${page.tier.toUpperCase()} RULE`);
    put("opening", openingText(page));
    put("record-status", "This visit was recorded.");
  } catch {
    put("record-status", "The service could not confirm this visit was recorded. The page remains closed.");
  }
  // Fetch after the POST so the count includes this visit. Never retry the POST:
  // a lost response could otherwise turn one blocked visit into multiple hits.
  try {
    const response = await request(`${SERVICE}/ext/block-counts?pattern=${encodeURIComponent(pattern)}`, { cache: "no-store", signal: AbortSignal.timeout(5000) });
    if (!response.ok) return;
    const counts = await response.json() as BlockCounts;
    for (const [key, id] of [["today", "count-today"], ["thisWeek", "count-week"], ["fourWeekMean", "count-mean"]] as const) {
      if (typeof counts[key] === "number" && Number.isFinite(counts[key]) && counts[key] >= 0) put(id, String(counts[key]));
    }
  } catch { /* Unavailable counts stay unknown, never a fabricated zero. */ }
}

if (typeof document !== "undefined" && document.getElementById("block-page")) {
  void loadBlockPage(document, location.search);
}
