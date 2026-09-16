/** Small date helpers. Kept in one place so formats cannot drift between screens. */

/** Today as the yyyy-MM-dd the API expects. */
export function today(): string {
  return toApiDate(new Date());
}

export function toApiDate(d: Date): string {
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${d.getFullYear()}-${pad(d.getMonth() + 1)}-${pad(d.getDate())}`;
}

export function daysAgo(n: number): string {
  const d = new Date();
  d.setDate(d.getDate() - n);
  return toApiDate(d);
}

/**
 * Splits a duration into days, hours, minutes and seconds.
 *
 * Takes seconds already elapsed rather than a deadline, because that is what the
 * service stores. There is no target timestamp anywhere in this app to compare a
 * clock against, which is exactly why moving the system clock does nothing.
 */
export function splitDuration(totalSeconds: number) {
  const s = Math.max(0, Math.floor(totalSeconds));
  return {
    days: Math.floor(s / 86_400),
    hours: Math.floor((s % 86_400) / 3_600),
    minutes: Math.floor((s % 3_600) / 60),
    seconds: s % 60,
  };
}

/** A short UTC stamp for log rows and timestamps, matching the mockup's style. */
export function shortUtc(iso: string | null | undefined): string {
  if (!iso) return "—";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "—";
  const pad = (n: number) => String(n).padStart(2, "0");
  const month = d.toLocaleString("en", { month: "short", timeZone: "UTC" }).toUpperCase();
  return `${pad(d.getUTCDate())} ${month} ${pad(d.getUTCHours())}:${pad(d.getUTCMinutes())} UTC`;
}

/** Just the clock part, for a log row's left column. */
export function clockOnly(iso: string | null | undefined): string {
  if (!iso) return "--:--";
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return "--:--";
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${pad(d.getHours())}:${pad(d.getMinutes())}`;
}
