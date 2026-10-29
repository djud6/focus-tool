/**
 * Reading the short things people type in a hurry: a captured thought, or a
 * command-palette line like "block twitch 9-5". Pure functions, so they are tested
 * without a window.
 */
import { PACKS } from "./packs";
import { toApiDate } from "./time";

export type Captured = { title: string; minutes: number | null; date: string; tomorrow: boolean };

/**
 * "email prof lee 10m /tomorrow" -> a task for tomorrow with a ten-minute estimate.
 * Times are 45m, 1h, 1h30, 1h30m or 1.5h, at the end of the line.
 */
export function parseCapture(text: string, now = new Date()): Captured | null {
  let rest = text.trim();
  const tomorrow = /(^|\s)\/tomorrow\b/i.test(rest);
  rest = rest.replace(/(^|\s)\/tomorrow\b/gi, " ").trim();

  let minutes: number | null = null;
  const time = /\s(\d+(?:\.\d+)?)\s*(h|hr|hrs|hours?)\s*(?:(\d{1,2})\s*m?)?$|\s(\d{1,3})\s*(m|min|mins|minutes?)$/i.exec(` ${rest}`);
  if (time) {
    minutes = time[1] !== undefined
      ? Math.round(Number(time[1]) * 60 + (time[3] ? Number(time[3]) : 0))
      : Number(time[4]);
    rest = ` ${rest}`.slice(0, time.index).trim();
  }

  if (!rest) return null;
  const date = new Date(now);
  if (tomorrow) date.setDate(date.getDate() + 1);
  return { title: rest, minutes: minutes && minutes > 0 ? Math.min(minutes, 1440) : null, date: toApiDate(date), tomorrow };
}

export type BlockCommand = { pattern: string; from: string | null; to: string | null };

/**
 * "block twitch 9-5", "block reddit.com 21:30-23:00", "block steam.exe".
 * A bare name is matched against the packs, else becomes name.com. Hours read as afternoon when
 * the range would otherwise run backwards, so "9-5" is 09:00-17:00.
 */
export function parseBlockCommand(text: string): BlockCommand | null {
  const m = /^\s*block\s+([a-z0-9.:\-/]+)(?:\s+(\d{1,2})(?::(\d{2}))?\s*(?:-|to|–)\s*(\d{1,2})(?::(\d{2}))?)?\s*$/i.exec(text);
  if (!m) return null;
  let pattern = m[1].toLowerCase().replace(/^https?:\/\//, "").replace(/^www\./, "").replace(/\/$/, "");
  // A bare name is looked up in the pack catalog first ("twitch" is twitch.tv, "steam"
  // the app), and only then guessed as a .com.
  if (!pattern.includes(".")) {
    const known = [...PACKS.flatMap(p => p.apps), ...PACKS.flatMap(p => p.sites)].find(e => e.startsWith(`${pattern}.`));
    pattern = known ?? `${pattern}.com`;
  }
  if (m[2] === undefined) return { pattern, from: null, to: null };

  const fromH = Number(m[2]);
  let toH = Number(m[4]);
  const fromM = Number(m[3] ?? 0), toM = Number(m[5] ?? 0);
  if (toH * 60 + toM <= fromH * 60 + fromM && toH < 12) toH += 12;
  if (fromH > 23 || toH > 23 || fromM > 59 || toM > 59) return null;
  const pad = (n: number) => String(n).padStart(2, "0");
  return { pattern, from: `${pad(fromH)}:${pad(fromM)}`, to: `${pad(toH)}:${pad(toM)}` };
}
