/**
 * What every screen needs to know about the service, fetched once and shared:
 * whether it is answering, whether blocking is on, what a focus block holds, and
 * which session is running. Polled, because enforcement changes on its own at a
 * window boundary and a figure that silently went stale is worse than none.
 */
import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { getFocus, getSessions, getStatus, ServiceError, type Focus, type PomodoroSession, type Status } from "./api";
import { today } from "./time";

export type Service = {
  status: Status | null;
  /** Why the service cannot be reached, or null while it answers. */
  offline: string | null;
  focus: Focus | null;
  running: PomodoroSession | null;
  sessions: PomodoroSession[];
  /** Ask again now, after an action changed something. */
  refresh: () => Promise<void>;
};

const ServiceContext = createContext<Service>({
  status: null, offline: null, focus: null, running: null, sessions: [], refresh: async () => undefined,
});

export function ServiceProvider({ children, pollMs = 5000 }: { children: ReactNode; pollMs?: number }) {
  const [state, setState] = useState<Omit<Service, "refresh">>({ status: null, offline: null, focus: null, running: null, sessions: [] });
  const alive = useRef(true);

  const refresh = useCallback(async () => {
    try {
      const [status, focus, sessions] = await Promise.all([getStatus(), getFocus(), getSessions(today(), today())]);
      if (!alive.current) return;
      setState({ status, focus, sessions, running: sessions.find(s => s.outcome === "running") ?? null, offline: null });
    } catch (e) {
      if (!alive.current) return;
      setState(s => ({ ...s, status: null, offline: e instanceof ServiceError ? e.message : "The background helper could not be reached." }));
    }
  }, []);

  useEffect(() => {
    alive.current = true;
    void refresh();
    const timer = setInterval(() => void refresh(), pollMs);
    return () => { alive.current = false; clearInterval(timer); };
  }, [refresh, pollMs]);

  return <ServiceContext.Provider value={{ ...state, refresh }}>{children}</ServiceContext.Provider>;
}

export const useService = () => useContext(ServiceContext);

/* Navigation and the app-wide actions any screen can trigger. */

export type Dest = "today" | "plan" | "focus" | "insights" | "settings";

/** A focus block someone is about to start; the pre-start dialog confirms it. */
export type StartRequest = { title: string; minutes: number; taskId?: string | null; fixedMinutes?: boolean };

export type Nav = {
  dest: Dest;
  tab: string | null;
  go: (dest: Dest, tab?: string | null) => void;
  openPalette: () => void;
  openCapture: () => void;
  startFocus: (request: StartRequest) => void;
  openReview: () => void;
};

const NavContext = createContext<Nav>({
  dest: "today", tab: null, go: () => undefined, openPalette: () => undefined, openCapture: () => undefined,
  startFocus: () => undefined, openReview: () => undefined,
});

export const NavProvider = NavContext.Provider;
export const useNav = () => useContext(NavContext);

/** Seconds left in a session, counted from its stored start so every window agrees. */
export function secondsLeft(session: PomodoroSession, now = Date.now()): number {
  const started = new Date(session.startedAtUtc).getTime();
  return Math.round(session.plannedMinutes * 60 - (now - started) / 1000);
}

/** Re-renders every `ms`, for countdowns. */
export function useTick(ms = 1000) {
  const [, setN] = useState(0);
  useEffect(() => {
    const t = setInterval(() => setN(n => n + 1), ms);
    return () => clearInterval(t);
  }, [ms]);
}

/** The "first tiny step" typed before a block, kept beside the session it belongs to. */
const STEPS_KEY = "follow-through.tiny-steps";

export function tinyStepFor(sessionId: string): string | null {
  try {
    return (JSON.parse(localStorage.getItem(STEPS_KEY) ?? "{}") as Record<string, string>)[sessionId] ?? null;
  } catch {
    return null;
  }
}

export function rememberTinyStep(sessionId: string, step: string) {
  try {
    const all = JSON.parse(localStorage.getItem(STEPS_KEY) ?? "{}") as Record<string, string>;
    const kept = Object.fromEntries(Object.entries(all).slice(-20));
    localStorage.setItem(STEPS_KEY, JSON.stringify({ ...kept, [sessionId]: step }));
  } catch {
    // Only a reminder for the person; losing it changes nothing.
  }
}
