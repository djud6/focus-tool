/**
 * TIMER — the standalone pomodoro.
 *
 * This is the one clock in the app that is allowed to tick locally, and the
 * reason is that nothing is lifted by it. The focus block's end is kept by the
 * service, not by this countdown.
 *
 * It still reads its truth from the server. The remaining time is derived from
 * the session's own startedAtUtc every tick rather than counted down from a
 * local variable, so closing the app, reloading, or coming back an hour later
 * shows the real figure instead of a stale one.
 *
 * A work session blocks the focus list until its planned end, and stopping early
 * does not lift that. A session can only ever add blocks: it never unlocks
 * anything, so "finish a session, earn YouTube" stays impossible.
 */
import { useEffect, useMemo, useRef, useState } from "react";
import {
  finishSession,
  getSessions,
  getTasks,
  startSession,
  type PomodoroSession,
  type Task,
} from "../api";
import { Chip, Digit, Empty, Panel, Row } from "../components";
import { FocusList } from "./FocusList";
import { clockOnly, daysAgo, today } from "../time";

/** The lengths the panel offers. Anything else is a number, not a habit. */
const WORK_LENGTHS = [25, 45, 50];
const BREAK_LENGTHS = [5, 10, 15];

export function Timer({ dashboard = false, blockingOn = null }: { dashboard?: boolean; blockingOn?: boolean | null }) {
  const [sessions, setSessions] = useState<PomodoroSession[] | null>(null);
  const [tasks, setTasks] = useState<Task[]>([]);
  const [phase, setPhase] = useState<"work" | "break">("work");
  const [minutes, setMinutes] = useState(25);
  const [taskId, setTaskId] = useState<string>("");
  const [busy, setBusy] = useState(false);

  // Drives the on-screen tick. The value itself is never the source of the
  // figure, only what makes the component recompute it from startedAtUtc.
  const [tick, setTick] = useState(0);

  async function refresh() {
    const [s, t] = await Promise.all([getSessions(daysAgo(6), today()), getTasks(today())]);
    setSessions(s);
    setTasks(t);
  }

  useEffect(() => {
    void refresh();
  }, []);

  useEffect(() => {
    const timer = setInterval(() => setTick((n) => n + 1), 1000);
    return () => clearInterval(timer);
  }, []);

  const running = sessions?.find((s) => s.outcome === "running") ?? null;

  const remaining = useMemo(() => {
    // A session stamped without a start time cannot be counted down; it shows as
    // its full length rather than as long overdue and finished on the spot.
    if (!running) return null;
    if (!running.startedAtUtc) return running.plannedMinutes * 60;
    const started = new Date(running.startedAtUtc).getTime();
    const elapsed = Math.floor((Date.now() - started) / 1000);
    return running.plannedMinutes * 60 - elapsed;
    // tick is what re-runs this each second; startedAtUtc is what it reads, so a
    // reload or a sleeping machine still lands on the right number.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [running, tick]);

  // Finishing is the server's business, so the moment the local figure crosses
  // zero the session is closed there rather than just displayed as done.
  const closing = useRef(false);
  useEffect(() => {
    if (!running || remaining === null || remaining > 0 || closing.current) return;
    closing.current = true;
    void (async () => {
      try {
        // The mini timer may have closed it first; either way, show what is stored.
        await finishSession(running.id, "completed").catch(() => undefined);
        await refresh();
      } finally {
        closing.current = false;
      }
    })();
  }, [running, remaining]);

  async function begin() {
    setBusy(true);
    try {
      await startSession(minutes, phase, taskId || undefined);
      await refresh();
    } finally {
      setBusy(false);
    }
  }

  async function stop(outcome: "completed" | "abandoned") {
    if (!running) return;
    setBusy(true);
    try {
      await finishSession(running.id, outcome);
      await refresh();
    } finally {
      setBusy(false);
    }
  }

  const finishedToday =
    sessions?.filter(
      (s) =>
        s.outcome === "completed" &&
        s.phase === "work" &&
        new Date(s.startedAtUtc).toDateString() === new Date().toDateString(),
    ).length ?? 0;

  return (
    <div className="stack">
      <Panel
        title={running ? `${running.phase === "work" ? "Work" : "Break"} session` : "Start a session"}
        aside={
          running ? (
            <Chip tone={running.phase === "work" ? "on" : "plain"}>
              <i className="dot" />
              Running
            </Chip>
          ) : (
            <Chip>{`${finishedToday} done today`}</Chip>
          )
        }
        footnote="A work session blocks your focus list until its planned end"
      >
        {running && remaining !== null ? (
          <Live remaining={remaining} session={running} tasks={tasks} busy={busy} onStop={stop} />
        ) : (
          <Setup
            compact={dashboard}
            phase={phase}
            minutes={minutes}
            taskId={taskId}
            tasks={tasks}
            busy={busy}
            onPhase={(p) => {
              setPhase(p);
              setMinutes(p === "work" ? 25 : 5);
            }}
            onMinutes={setMinutes}
            onTask={setTaskId}
            onStart={begin}
          />
        )}
      </Panel>

      {!dashboard && <FocusList blockingOn={blockingOn} />}

      {!dashboard && <Panel title="Last seven days" aside={sessions ? <Chip>{`${sessions.length}`}</Chip> : undefined}>
        <History sessions={sessions} tasks={tasks} />
      </Panel>}
    </div>
  );
}

function Setup({
  compact = false,
  phase,
  minutes,
  taskId,
  tasks,
  busy,
  onPhase,
  onMinutes,
  onTask,
  onStart,
}: {
  compact?: boolean;
  phase: "work" | "break";
  minutes: number;
  taskId: string;
  tasks: Task[];
  busy: boolean;
  onPhase: (p: "work" | "break") => void;
  onMinutes: (m: number) => void;
  onTask: (id: string) => void;
  onStart: () => void;
}) {
  const lengths = phase === "work" ? WORK_LENGTHS : BREAK_LENGTHS;
  const open = tasks.filter((t) => t.status !== "completed" && t.status !== "abandoned");

  if (compact) return <>
    <label className="label" htmlFor="dashboard-task">Work block</label>
    <select id="dashboard-task" className="input" value={taskId} onChange={e => onTask(e.target.value)} style={{ margin: "10px 0 18px" }}>
      <option value="">Choose a task, or start without one</option>
      {open.map(task => <option key={task.id} value={task.id}>{task.title}</option>)}
    </select>
    <div className="digits" style={{ marginBottom: 20 }}>
      <Digit value={minutes} unit="MIN" large /><Digit value={0} unit="SEC" large />
    </div>
    <button type="button" className="btn" disabled={busy} onClick={onStart}>{busy ? "Starting" : "Start"}</button>
  </>;

  return (
    <>
      <div className="digits" style={{ marginBottom: 16 }}>
        <Digit value={minutes} unit="MINUTES" large />
      </div>

      <Row k="PHASE">
        <span className="cluster" style={{ justifyContent: "flex-end" }}>
          {(["work", "break"] as const).map((p) => (
            <button
              key={p}
              type="button"
              className={p === phase ? "btn" : "btn ghost"}
              onClick={() => onPhase(p)}
            >
              {p === "work" ? "Work" : "Break"}
            </button>
          ))}
        </span>
      </Row>

      <Row k="LENGTH">
        <span className="cluster" style={{ justifyContent: "flex-end" }}>
          {lengths.map((m) => (
            <button
              key={m}
              type="button"
              className={m === minutes ? "btn" : "btn ghost"}
              onClick={() => onMinutes(m)}
            >
              {m}m
            </button>
          ))}
        </span>
      </Row>

      <Row k="AGAINST">
        {open.length === 0 ? (
          <span style={{ color: "var(--text-4)" }}>No open task today</span>
        ) : (
          <select
            id="pomodoro-task"
            className="input"
            value={taskId}
            onChange={(e) => onTask(e.target.value)}
            style={{ maxWidth: 260 }}
          >
            <option value="">Nothing in particular</option>
            {open.map((t) => (
              <option key={t.id} value={t.id}>
                {t.title}
              </option>
            ))}
          </select>
        )}
      </Row>

      <p className="prose" style={{ margin: "12px 0 0" }}>
        Attaching a task records what the session was for. It has no effect on the task and none
        at all on the blocker.
      </p>

      <div className="cluster" style={{ marginTop: 14 }}>
        <button type="button" className="btn" disabled={busy} onClick={onStart}>
          {busy ? "Starting" : "Start"}
        </button>
      </div>
    </>
  );
}

function Live({
  remaining,
  session,
  tasks,
  busy,
  onStop,
}: {
  remaining: number;
  session: PomodoroSession;
  tasks: Task[];
  busy: boolean;
  onStop: (outcome: "completed" | "abandoned") => void;
}) {
  const left = Math.max(0, remaining);
  const attached = tasks.find((t) => t.id === session.taskId);

  return (
    <>
      <div className="digits" style={{ marginBottom: 16 }}>
        <Digit value={Math.floor(left / 60)} unit="MIN" large />
        <Digit value={left % 60} unit="SEC" large />
      </div>

      <Row k="STARTED">{clockOnly(session.startedAtUtc)}</Row>
      <Row k="PLANNED">{`${session.plannedMinutes} minutes`}</Row>
      <Row k="AGAINST">
        {attached ? attached.title : <span style={{ color: "var(--text-4)" }}>Nothing attached</span>}
      </Row>

      <div className="cluster" style={{ marginTop: 14 }}>
        <button type="button" className="btn" disabled={busy} onClick={() => onStop("completed")}>
          Finish now
        </button>
        <button
          type="button"
          className="btn danger"
          disabled={busy}
          onClick={() => onStop("abandoned")}
        >
          Abandon
        </button>
      </div>

      <p className="prose" style={{ margin: "12px 0 0", color: "var(--text-4)" }}>
        Abandoning is recorded as abandoned rather than quietly dropped, because the Insight Log
        is only worth reading if it records what actually happened.
      </p>
    </>
  );
}

export function History({ sessions, tasks }: { sessions: PomodoroSession[] | null; tasks: Task[] }) {
  if (sessions === null) return <Empty>Loading</Empty>;

  const finished = sessions.filter((s) => s.outcome !== "running");
  if (finished.length === 0) return <Empty>No sessions yet</Empty>;

  const ordered = [...finished].sort(
    (a, b) => new Date(b.startedAtUtc).getTime() - new Date(a.startedAtUtc).getTime(),
  );

  return (
    <div>
      {ordered.map((s) => {
        const attached = tasks.find((t) => t.id === s.taskId);
        return (
          <div className="row" key={s.id}>
            <span className="v" style={{ textAlign: "left" }}>
              {`${s.plannedMinutes}m ${s.phase}`}
              {attached ? ` · ${attached.title}` : ""}
            </span>
            <span className="cluster">
              <span className="num" style={{ fontSize: 10.5, color: "var(--text-4)" }}>
                {clockOnly(s.startedAtUtc)}
              </span>
              <Chip tone={s.outcome === "completed" ? "on" : "warn"}>{s.outcome}</Chip>
            </span>
          </div>
        );
      })}
    </div>
  );
}
