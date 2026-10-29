/**
 * Reading a saved day plan against the clock: what is on now, and what is next.
 * Shared by the NOW screen and the mini timer so they always agree.
 */
import type { PlanBlock } from "./api";

/** "HH:mm" to minutes after midnight. */
export function minutesOf(time: string): number {
  const [h, m] = time.split(":").map(Number);
  return h * 60 + m;
}

export function nowMinutes(date = new Date()): number {
  return date.getHours() * 60 + date.getMinutes() + date.getSeconds() / 60;
}

export type Cue = {
  /** The block on now, if any. */
  current: PlanBlock | null;
  /** The next focus block that has not started yet. */
  next: PlanBlock | null;
  /** Minutes left in the current block. */
  leftInCurrent: number;
  /** Minutes until the next focus block starts. */
  untilNext: number;
};

export function cue(blocks: PlanBlock[], at = nowMinutes()): Cue {
  const current = blocks.find(b => minutesOf(b.start) <= at && at < minutesOf(b.end)) ?? null;
  const next = blocks.find(b => b.kind === "focus" && minutesOf(b.start) > at) ?? null;

  return {
    current,
    next,
    leftInCurrent: current ? Math.max(1, Math.round(minutesOf(current.end) - at)) : 0,
    untilNext: next ? Math.max(0, Math.round(minutesOf(next.start) - at)) : 0,
  };
}

/** How long a focus session started now should run to finish the block it belongs to. */
export function sessionMinutesFor(block: PlanBlock, at = nowMinutes()): number {
  const start = Math.max(minutesOf(block.start), at);
  return Math.max(5, Math.round(minutesOf(block.end) - start));
}

/* ── The day as a timeline ─────────────────────────────────────────────────── */

const pad = (n: number) => String(n).padStart(2, "0");
const clock = (m: number) => `${pad(Math.floor(m / 60) % 24)}:${pad(Math.round(m) % 60)}`;

export const WEEKDAY_NAMES = ["sunday", "monday", "tuesday", "wednesday", "thursday", "friday", "saturday"] as const;
export const weekdayOf = (date = new Date()) => WEEKDAY_NAMES[date.getDay()];

/** A timeline row: a plan block, or an open stretch between blocks. */
export type Slot = { start: string; end: string; kind: PlanBlock["kind"] | "free"; title: string; taskId?: string | null };

/**
 * Fills the stretches between blocks with "free" rows, from `from` to `to`.
 * Gaps under fifteen minutes are left out; they read as noise, not time.
 */
export function withGaps(blocks: PlanBlock[], from: string, to: string): Slot[] {
  const sorted = [...blocks].sort((a, b) => minutesOf(a.start) - minutesOf(b.start));
  const out: Slot[] = [];
  let cursor = minutesOf(from);
  const end = minutesOf(to);
  for (const b of sorted) {
    const s = minutesOf(b.start);
    if (s - cursor >= 15) out.push({ start: clock(cursor), end: b.start, kind: "free", title: "Free" });
    out.push(b);
    cursor = Math.max(cursor, minutesOf(b.end));
  }
  if (end - cursor >= 15) out.push({ start: clock(cursor), end: clock(end), kind: "free", title: "Free" });
  return out;
}

/** Fixed things on a date as plan blocks: weekly events for that weekday, and one-off events. */
export function fixedBlocks(
  date: Date,
  recurring: { title: string; day: string; start: string; end: string }[],
  events: { title: string; startsAt: string; endsAt: string; allDay?: boolean }[],
): PlanBlock[] {
  const day = weekdayOf(date);
  const weekly = recurring.filter(r => r.day === day).map(r => ({ start: r.start, end: r.end, kind: "event" as const, title: r.title }));
  const once = events.filter(e => !e.allDay).map(e => {
    const s = new Date(e.startsAt), f = new Date(e.endsAt);
    return { start: clock(s.getHours() * 60 + s.getMinutes()), end: clock(f.getHours() * 60 + f.getMinutes()), kind: "event" as const, title: e.title };
  });
  return [...weekly, ...once].sort((a, b) => minutesOf(a.start) - minutesOf(b.start));
}

/** The next five-minute mark from now, as HH:mm: where a replan starts. */
export function replanStart(at = nowMinutes()): string {
  return clock(Math.min(23 * 60 + 55, Math.ceil(at / 5) * 5));
}

/**
 * A replanned day: what already happened stays as it was; the draft for the rest
 * starts at `from`. Fixed events from the draft are kept only once.
 */
export function mergeReplan(saved: PlanBlock[], draft: PlanBlock[], from: string): PlanBlock[] {
  const cut = minutesOf(from);
  const past = saved.filter(b => minutesOf(b.end) <= cut || (b.kind === "event" && minutesOf(b.start) < cut));
  const later = draft.filter(b => minutesOf(b.start) >= cut && !past.some(p => p.kind === "event" && p.start === b.start && p.title === b.title));
  return [...past, ...later].sort((a, b) => minutesOf(a.start) - minutesOf(b.start));
}
