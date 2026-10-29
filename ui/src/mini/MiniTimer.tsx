/**
 * The mini timer: a small always-on-top window in the corner of the screen.
 *
 * It reads the same sessions as the TIMER screen and counts down from the stored
 * start, so it and the main window always agree. When a session ends it is the one
 * that says so (chime, notification, a jumping dinosaur), because it is the window
 * that is still there when the main one is closed or buried.
 */
import { useEffect, useRef, useState } from "react";
import { invoke, isTauri } from "@tauri-apps/api/core";
import {
  finishSession,
  getFocus,
  getPlan,
  getSessions,
  getStatus,
  startSession,
  type Focus,
  type PlanBlock,
  type PomodoroSession,
} from "../api";
import { cue, minutesOf, nowMinutes, sessionMinutesFor } from "../plan";
import { today } from "../time";
import { applyAppearance, usePrefs } from "../prefs";
import { Dino } from "./Dino";
import { chime } from "./chime";
import "./mini.css";

type Done = { phase: "work" | "break"; minutes: number };

function remainingOf(session: PomodoroSession): number {
  if (!session.startedAtUtc) return session.plannedMinutes * 60;
  const elapsed = Math.floor((Date.now() - new Date(session.startedAtUtc).getTime()) / 1000);
  return session.plannedMinutes * 60 - elapsed;
}

const pad = (n: number) => String(n).padStart(2, "0");

export function MiniTimer() {
  const prefs = usePrefs();
  useEffect(() => applyAppearance(prefs), [prefs]);
  const [running, setRunning] = useState<PomodoroSession | null>(null);
  const [focus, setFocus] = useState<Focus | null>(null);
  const [blockingOn, setBlockingOn] = useState<boolean | null>(null);
  const [offline, setOffline] = useState(false);
  const [done, setDone] = useState<Done | null>(null);
  const [busy, setBusy] = useState(false);
  const [plan, setPlan] = useState<PlanBlock[]>([]);
  const [, setTick] = useState(0);
  const reminded = useRef(new Set<string>());
  const celebrated = useRef(new Set<string>());
  const watching = useRef<PomodoroSession | null>(null);

  async function refresh() {
    try {
      const [sessions, f, status, blocks] = await Promise.all([
        getSessions(today(), today()), getFocus(), getStatus(), getPlan(today()),
      ]);
      setOffline(false);
      setPlan(blocks);
      setFocus(f);
      setBlockingOn(status.enforcementActive);

      const current = sessions.find(s => s.outcome === "running") ?? null;
      // The main window can close a session first; it still deserves a celebration.
      const previous = watching.current;
      if (previous && !current) {
        const ended = sessions.find(s => s.id === previous.id);
        if (ended?.outcome === "completed") celebrate(previous);
      }
      watching.current = current;
      setRunning(current);
    } catch {
      setOffline(true);
    }
  }

  function celebrate(session: PomodoroSession) {
    if (celebrated.current.has(session.id)) return;
    celebrated.current.add(session.id);

    const phase = session.phase === "work" ? "work" : "break";
    setDone({ phase, minutes: session.plannedMinutes });
    if (prefs.chime) chime();
    if (isTauri()) {
      void invoke("notify", {
        title: phase === "work" ? "Focus session done!" : "Break's over",
        body: phase === "work"
          ? `${session.plannedMinutes} minutes of focus. Time for a break.`
          : "Ready for another focus session?",
      }).catch(() => undefined);
    }
  }

  useEffect(() => {
    void refresh();
    const poll = setInterval(() => void refresh(), 5000);
    const tick = setInterval(() => setTick(n => n + 1), 1000);
    return () => { clearInterval(poll); clearInterval(tick); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const remaining = running ? remainingOf(running) : null;
  const planCue = cue(plan);
  const planned = planCue.current?.kind === "focus" ? planCue.current : planCue.next;

  // Reminders from the day plan: once five minutes before a focus block, and once if
  // its start has passed by two minutes with nothing running. Each fires once a day.
  useEffect(() => {
    if (offline || !prefs.reminders) return;
    const now = nowMinutes();
    const remind = (key: string, title: string, body: string) => {
      const id = `${today()}:${key}`;
      if (reminded.current.has(id)) return;
      reminded.current.add(id);
      if (prefs.chime) chime();
      if (isTauri()) void invoke("notify", { title, body }).catch(() => undefined);
    };

    const next = planCue.next;
    if (next && planCue.untilNext > 0 && planCue.untilNext <= 5) {
      remind(`soon:${next.start}`, `Coming up at ${next.start}`, `${next.title}. The dino is ready when you are.`);
    }

    const current = planCue.current;
    if (current?.kind === "focus" && !running && now - minutesOf(current.start) >= 2) {
      remind(`late:${current.start}`, `${current.title} was planned for ${current.start}`, "Start it now? Even ten minutes counts.");
    }
  });

  // Crossing zero closes the session at the service, then celebrates.
  useEffect(() => {
    if (!running || remaining === null || remaining > 0) return;
    const session = running;
    watching.current = null;
    setRunning(null);
    celebrate(session);
    void finishSession(session.id, "completed").catch(() => undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [running, remaining]);

  async function start(phase: "work" | "break", minutes: number, taskId?: string) {
    chime.unlock();
    setDone(null);
    setBusy(true);
    try {
      await startSession(minutes, phase, taskId);
      await refresh();
    } catch {
      setOffline(true);
    } finally {
      setBusy(false);
    }
  }

  async function stopRunning() {
    if (!running) return;
    setBusy(true);
    try {
      await finishSession(running.id, "abandoned");
      watching.current = null;
      await refresh();
    } finally {
      setBusy(false);
    }
  }

  const state = offline ? "offline" : done ? "done" : running ? (running.phase === "work" ? "work" : "break") : "idle";
  const left = Math.max(0, remaining ?? 0);
  const focusUntil = focus?.activeUntilUtc ? new Date(focus.activeUntilUtc) : null;
  const clock = (d: Date) => `${pad(d.getHours())}:${pad(d.getMinutes())}`;
  const stop = (e: React.MouseEvent) => e.stopPropagation();

  // One state word, one big line, one short note, and at most two buttons.
  const view: { state: string; big: string; word?: boolean; note: string; primary?: { label: string; run: () => void }; quiet?: { label: string; run: () => void } } =
    state === "offline" ? {
      state: "Offline", big: "Zzz", word: true, note: "The helper isn't answering. It reconnects on its own.",
      primary: { label: "Open app", run: () => { if (isTauri()) void invoke("show_main"); } },
    } : state === "done" ? {
      state: done!.phase === "work" ? "Nice work!" : "Break's over", big: "✓", word: true,
      note: done!.phase === "work" ? "You showed up." : "Ready when you are.",
      primary: done!.phase === "work"
        ? { label: "Start break", run: () => void start("break", 5) }
        : planned ? { label: "Start next", run: () => void start("work", sessionMinutesFor(planned), planned.taskId ?? undefined) } : { label: `Focus ${prefs.focusMinutes}`, run: () => void start("work", prefs.focusMinutes) },
      quiet: { label: "Later", run: () => setDone(null) },
    } : running ? {
      state: running.phase === "work" ? "Focusing" : "On break",
      big: `${pad(Math.floor(left / 60))}:${pad(left % 60)}`,
      note: running.phase === "work"
        ? blockingOn === false ? "Blocking is off" : focusUntil && focus!.activePatterns.length ? `Blocked until ${clock(focusUntil)}` : "One thing at a time"
        : "Take a breath",
      primary: { label: running.phase === "work" ? "Stop timer" : "End break", run: () => void stopRunning() },
    } : planned ? {
      state: "Ready?", big: planned === planCue.current ? "Now" : planned.start, word: planned === planCue.current,
      note: `Next: ${planned.title}`,
      primary: { label: "Start", run: () => void start("work", sessionMinutesFor(planned), planned.taskId ?? undefined) },
    } : {
      state: "Idle", big: "Ready?", word: true, note: "No plan yet today",
      primary: { label: "Plan my day", run: () => { if (isTauri()) void invoke("show_main"); } },
      quiet: { label: `${prefs.focusMinutes}m`, run: () => void start("work", prefs.focusMinutes) },
    };

  return (
    <div className="mini" data-state={state} onClick={() => { if (done) setDone(null); }}>
      <header className="mini-bar" data-tauri-drag-region>
        <span className="mini-label" data-tauri-drag-region>✳ Follow-Through</span>
        <span className="mini-actions">
          <button type="button" title="Open Follow-Through" aria-label="Open Follow-Through"
            onClick={e => { stop(e); if (isTauri()) void invoke("show_main"); }}>↗</button>
          <button type="button" title="Hide the mini timer" aria-label="Hide the mini timer"
            onClick={e => { stop(e); if (isTauri()) void invoke("set_mini_visible", { visible: false }); }}>–</button>
        </span>
      </header>

      <Dino />

      <p className="mini-state">{view.state}</p>
      <p className={view.word ? "mini-time word" : "mini-time"} role={running ? "timer" : undefined}>{view.big}</p>
      <p className="mini-note">{view.note}</p>
      <div className="mini-buttons">
        {view.primary && <button type="button" disabled={busy} onClick={e => { stop(e); view.primary!.run(); }}>{view.primary.label}</button>}
        {view.quiet && <button type="button" className="quiet" disabled={busy} onClick={e => { stop(e); view.quiet!.run(); }}>{view.quiet.label}</button>}
      </div>
    </div>
  );
}
