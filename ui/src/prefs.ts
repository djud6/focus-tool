/**
 * Preferences that belong to this window rather than to the service: theme, motion,
 * how a day is laid out, which suggestions were turned down. Kept in localStorage,
 * because none of it changes what is blocked and all of it is safe to lose.
 *
 * Anything that does change enforcement lives in the service and goes through its
 * API, where tightening and loosening are told apart. Nothing here can loosen.
 */
import { useSyncExternalStore } from "react";

export type Theme = "system" | "light" | "dark";

export type Prefs = {
  theme: Theme;
  reduceMotion: boolean;
  focusMinutes: 25 | 50;
  dayStart: string;
  dayEnd: string;
  lunch: boolean;
  lunchStart: string;
  reminders: boolean;
  chime: boolean;
  miniTimer: boolean;
  onboarded: boolean;
  /** Suggestion id to "never", or the time until which "not now" hides it. */
  dismissed: Record<string, "never" | number>;
  /** The last date the end-of-day review was finished, so it is offered once. */
  reviewedOn: string | null;
  /** Accepted from Insights: new estimates are scaled by how long things really take. */
  estimateFactor: number | null;
};

export const DEFAULT_PREFS: Prefs = {
  theme: "system",
  reduceMotion: false,
  focusMinutes: 25,
  dayStart: "08:00",
  dayEnd: "22:00",
  lunch: true,
  lunchStart: "12:30",
  reminders: true,
  chime: true,
  miniTimer: true,
  onboarded: false,
  dismissed: {},
  reviewedOn: null,
  estimateFactor: null,
};

const KEY = "follow-through.prefs";
// The plan screen kept its own settings before the redesign; carry them over once.
const LEGACY_PLAN_KEY = "follow-through.plan-settings";

function read(): Prefs {
  try {
    const stored = JSON.parse(localStorage.getItem(KEY) ?? "null") as Partial<Prefs> | null;
    if (stored) return { ...DEFAULT_PREFS, ...stored };
    const legacy = JSON.parse(localStorage.getItem(LEGACY_PLAN_KEY) ?? "null") as Partial<Prefs> | null;
    return legacy ? { ...DEFAULT_PREFS, ...pick(legacy) } : DEFAULT_PREFS;
  } catch {
    return DEFAULT_PREFS;
  }
}

function pick(legacy: Partial<Prefs>): Partial<Prefs> {
  const { focusMinutes, lunch, lunchStart, dayEnd } = legacy;
  return Object.fromEntries(Object.entries({ focusMinutes, lunch, lunchStart, dayEnd }).filter(([, v]) => v !== undefined));
}

let current: Prefs = read();
const listeners = new Set<() => void>();

export function getPrefs(): Prefs {
  return current;
}

export function setPrefs(patch: Partial<Prefs>) {
  current = { ...current, ...patch };
  try {
    localStorage.setItem(KEY, JSON.stringify(current));
  } catch {
    // A remembered preference is a convenience; the defaults are fine without it.
  }
  listeners.forEach(l => l());
}

function subscribe(listener: () => void) {
  listeners.add(listener);
  // The mini timer is a second window on the same storage; keep both in step.
  const onStorage = (e: StorageEvent) => {
    if (e.key !== KEY) return;
    current = read();
    listener();
  };
  window.addEventListener("storage", onStorage);
  return () => {
    listeners.delete(listener);
    window.removeEventListener("storage", onStorage);
  };
}

export function usePrefs(): Prefs {
  return useSyncExternalStore(subscribe, getPrefs, getPrefs);
}

/** Applies theme and motion to the document. Called whenever either changes. */
export function applyAppearance(prefs: Prefs) {
  const root = document.documentElement;
  const dark = prefs.theme === "dark"
    || (prefs.theme === "system" && window.matchMedia?.("(prefers-color-scheme: dark)").matches);
  root.dataset.theme = dark ? "dark" : "light";
  if (prefs.reduceMotion) root.dataset.reduceMotion = "";
  else delete root.dataset.reduceMotion;
}

/** Whether a suggestion should show now, given what the person said last time. */
export function suggestionVisible(prefs: Prefs, id: string, now = Date.now()): boolean {
  const d = prefs.dismissed[id];
  if (d === undefined) return true;
  if (d === "never") return false;
  return now >= d;
}

export function dismissSuggestion(id: string, how: "never" | "later") {
  const until = how === "never" ? "never" : Date.now() + 24 * 60 * 60 * 1000;
  setPrefs({ dismissed: { ...getPrefs().dismissed, [id]: until } });
}
