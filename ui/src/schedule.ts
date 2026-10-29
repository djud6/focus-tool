/**
 * Translating between how a person describes a schedule and how rules store it.
 *
 * Rules store the windows when a target is *allowed*. That is the right shape
 * for the classifier, which asks "does this change allow anything new", but it
 * is rarely how anyone thinks. "Block YouTube 9 to 5 on weekdays" is five
 * blocked ranges; stored, it is the rest of the week split into allowed windows.
 *
 * So the editor lets you say either, and this module does the arithmetic on a
 * week of minutes: the same 10,080-slot shape the service's WeeklyMask uses, so
 * nothing is approximated between what you picked and what gets enforced.
 */
import type { TimeWindow } from "./api";

export const DAYS = [
  "monday",
  "tuesday",
  "wednesday",
  "thursday",
  "friday",
  "saturday",
  "sunday",
] as const;

export type Day = (typeof DAYS)[number];

export const DAY_SHORT: Record<Day, string> = {
  monday: "Mon",
  tuesday: "Tue",
  wednesday: "Wed",
  thursday: "Thu",
  friday: "Fri",
  saturday: "Sat",
  sunday: "Sun",
};

const MINUTES_PER_DAY = 1440;
const MINUTES_PER_WEEK = MINUTES_PER_DAY * 7;

/** "HH:mm" to minutes after midnight. Null for anything that is not a valid time. */
export function parseTime(value: string): number | null {
  const match = /^(\d{1,2}):(\d{2})$/.exec(value.trim());
  if (!match) return null;
  const hours = Number(match[1]);
  const minutes = Number(match[2]);
  if (hours > 23 || minutes > 59) return null;
  return hours * 60 + minutes;
}

function formatTime(minuteOfDay: number): string {
  const m = ((minuteOfDay % MINUTES_PER_DAY) + MINUTES_PER_DAY) % MINUTES_PER_DAY;
  return `${String(Math.floor(m / 60)).padStart(2, "0")}:${String(m % 60).padStart(2, "0")}`;
}

/** A week of minutes, Monday 00:00 first. true means allowed. */
type WeekMask = boolean[];

/**
 * Marks one daily range on each chosen day.
 *
 * An end at or before the start runs past midnight into the next day, the same
 * rule the service applies, so 22:00 to 07:00 is nine hours. Equal start and end
 * means the whole day.
 */
function markRange(mask: WeekMask, days: Day[], start: number, end: number, value: boolean) {
  const length = end > start ? end - start : MINUTES_PER_DAY - start + end;

  for (const day of days) {
    const origin = DAYS.indexOf(day) * MINUTES_PER_DAY + start;
    for (let i = 0; i < length; i++) {
      mask[(origin + i) % MINUTES_PER_WEEK] = value;
    }
  }
}

/** One daily range, in minutes after midnight. An end at or before the start runs past midnight. */
export type Range = { start: number; end: number };

/** The windows to store when the target is blocked during each chosen range. */
export function windowsForBlocked(days: Day[], ranges: Range[]): TimeWindow[] {
  const mask: WeekMask = new Array(MINUTES_PER_WEEK).fill(true);
  for (const r of ranges) markRange(mask, days, r.start, r.end, false);
  return maskToWindows(mask);
}

/**
 * The windows to store when the target is blocked during particular slots, each on
 * its own day: "during my classes", where Monday's lecture and Thursday's lab differ.
 */
export function windowsForBlockedSlots(slots: { day: Day; start: number; end: number }[]): TimeWindow[] {
  const mask: WeekMask = new Array(MINUTES_PER_WEEK).fill(true);
  for (const s of slots) markRange(mask, [s.day], s.start, s.end, false);
  return maskToWindows(mask);
}

/** The windows to store when the target is allowed only during the chosen ranges. */
export function windowsForAllowed(days: Day[], ranges: Range[]): TimeWindow[] {
  const mask: WeekMask = new Array(MINUTES_PER_WEEK).fill(false);
  for (const r of ranges) markRange(mask, days, r.start, r.end, true);
  return maskToWindows(mask);
}

/**
 * Reads stored windows back as the blocked ranges the editor shows.
 *
 * Only when every day that has any blocked time has the same ranges, which is
 * every schedule the editor itself writes. Anything else returns null, and the
 * editor leaves that schedule as it is until it is changed.
 */
export function blockedRangesFrom(windows: TimeWindow[]): { days: Day[]; ranges: Range[] } | null {
  const allowed = windowsToMask(windows);
  const days: Day[] = [];
  let ranges: Range[] | null = null;

  for (const [index, day] of DAYS.entries()) {
    const own: Range[] = [];
    let runStart = -1;
    for (let m = 0; m <= MINUTES_PER_DAY; m++) {
      const blocked = m < MINUTES_PER_DAY && !allowed[index * MINUTES_PER_DAY + m];
      if (blocked && runStart === -1) runStart = m;
      if (!blocked && runStart !== -1) {
        own.push({ start: runStart, end: m % MINUTES_PER_DAY });
        runStart = -1;
      }
    }
    if (own.length === 0) continue;

    const key = JSON.stringify(own);
    if (ranges !== null && JSON.stringify(ranges) !== key) return null;
    ranges = own;
    days.push(day);
  }

  return ranges ? { days, ranges } : null;
}

export { formatTime };

/**
 * Turns allowed minutes back into the windows a rule stores.
 *
 * A stored window has to start and end on different clock times and is at most
 * a day long, so long runs are cut at midnight, and a run covering a whole day
 * is cut at noon as well. The cuts change the representation, never the minutes:
 * the service compares schedules minute by minute, so two windows side by side
 * mean exactly what one longer window would.
 */
export function maskToWindows(mask: WeekMask): TimeWindow[] {
  // Begin the scan at a blocked minute so no run is split at the end of the week.
  const origin = mask.indexOf(false);
  if (origin === -1) return fullWeek();

  const windows: TimeWindow[] = [];
  let runStart = -1;

  for (let step = 0; step <= MINUTES_PER_WEEK; step++) {
    const index = origin + step;
    const allowed = step < MINUTES_PER_WEEK && mask[index % MINUTES_PER_WEEK];

    if (allowed && runStart === -1) runStart = index;

    if (!allowed && runStart !== -1) {
      pushRun(windows, runStart, index - runStart);
      runStart = -1;
    }
  }

  return windows;
}

function pushRun(windows: TimeWindow[], start: number, length: number) {
  let at = start;
  let left = length;

  while (left > 0) {
    const minuteOfDay = at % MINUTES_PER_DAY;
    let piece = Math.min(left, MINUTES_PER_DAY - minuteOfDay);
    if (piece === MINUTES_PER_DAY) piece = MINUTES_PER_DAY / 2;

    windows.push({
      day: DAYS[Math.floor(at / MINUTES_PER_DAY) % 7],
      start: formatTime(minuteOfDay),
      end: formatTime(minuteOfDay + piece),
    });

    at += piece;
    left -= piece;
  }
}

function fullWeek(): TimeWindow[] {
  const windows: TimeWindow[] = [];
  pushRun(windows, 0, MINUTES_PER_WEEK);
  return windows;
}

function windowsToMask(windows: TimeWindow[]): WeekMask {
  const mask: WeekMask = new Array(MINUTES_PER_WEEK).fill(false);
  for (const w of windows) {
    const start = parseTime(w.start);
    const end = parseTime(w.end);
    if (start === null || end === null || !DAYS.includes(w.day as Day)) continue;
    markRange(mask, [w.day as Day], start, end, true);
  }
  return mask;
}

/**
 * Describes a scheduled rule in whichever terms are shorter.
 *
 * Built from the minutes rather than the stored windows, so a schedule reads
 * the same however it happens to be split: "Blocked Mon–Fri 09:00–17:00", not
 * the eight allowed windows that express it. A rule that is mostly blocked is
 * described by when it is allowed, so Reddit reads "Allowed Every day
 * 18:00–22:00" rather than a twenty-hour block that wraps midnight.
 */
export function describeSchedule(windows: TimeWindow[]): string {
  const allowed = windowsToMask(windows);
  const allowedMinutes = allowed.filter(Boolean).length;
  if (allowedMinutes === 0) return "Always blocked";
  if (allowedMinutes === MINUTES_PER_WEEK) return "Never blocked";

  return allowedMinutes < MINUTES_PER_WEEK / 2
    ? `Allowed ${describeRuns(allowed, true)}`
    : `Blocked ${describeRuns(allowed, false)}`;
}

/** The runs of minutes equal to `value`, grouped by clock time. */
function describeRuns(allowed: WeekMask, value: boolean): string {
  // Scan from a minute of the other kind so no run wraps the end of the week.
  const origin = allowed.indexOf(!value);
  const runs: { start: number; length: number }[] = [];
  let runStart = -1;

  for (let step = 0; step <= MINUTES_PER_WEEK; step++) {
    const index = origin + step;
    const inRun = step < MINUTES_PER_WEEK && allowed[index % MINUTES_PER_WEEK] === value;
    if (inRun && runStart === -1) runStart = index;
    if (!inRun && runStart !== -1) {
      runs.push({ start: runStart % MINUTES_PER_WEEK, length: index - runStart });
      runStart = -1;
    }
  }

  // Runs of a day or less group by their clock times, so five identical
  // weekday ranges read as one. Longer runs are listed as they are.
  const groups = new Map<string, number[]>();
  const long: string[] = [];

  for (const run of runs) {
    const day = Math.floor(run.start / MINUTES_PER_DAY);
    const startOfDay = run.start % MINUTES_PER_DAY;

    // Whole days from midnight to midnight read as days, not as a timestamp span.
    if (startOfDay === 0 && run.length % MINUTES_PER_DAY === 0) {
      const days = Array.from({ length: run.length / MINUTES_PER_DAY }, (_, i) => (day + i) % 7);
      const existing = groups.get("all day") ?? [];
      groups.set("all day", [...existing, ...days]);
      continue;
    }

    if (run.length > MINUTES_PER_DAY) {
      const endAt = (run.start + run.length) % MINUTES_PER_WEEK;
      long.push(
        `${DAY_SHORT[DAYS[day]]} ${formatTime(startOfDay)} – ` +
          `${DAY_SHORT[DAYS[Math.floor(endAt / MINUTES_PER_DAY)]]} ${formatTime(endAt)}`,
      );
      continue;
    }

    const key =
      run.length === MINUTES_PER_DAY && startOfDay === 0
        ? "all day"
        : `${formatTime(startOfDay)}–${formatTime(startOfDay + run.length)}`;
    groups.set(key, [...(groups.get(key) ?? []), day]);
  }

  const parts = [...groups.entries()].map(([range, days]) => `${formatDays(days)} ${range}`);
  return [...parts, ...long].join(" · ");
}

/** Monday-first day indices as "Mon–Fri", "Sat, Sun" or "Every day". */
export function formatDays(indices: number[]): string {
  const sorted = [...new Set(indices)].sort((a, b) => a - b);
  if (sorted.length === 7) return "Every day";

  const spans: string[] = [];
  let i = 0;
  while (i < sorted.length) {
    let j = i;
    while (j + 1 < sorted.length && sorted[j + 1] === sorted[j] + 1) j++;
    const from = DAY_SHORT[DAYS[sorted[i]]];
    const to = DAY_SHORT[DAYS[sorted[j]]];
    spans.push(j - i >= 2 ? `${from}–${to}` : j === i ? from : `${from}, ${to}`);
    i = j + 1;
  }
  return spans.join(", ");
}
