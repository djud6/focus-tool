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
