/**
 * NOW — today's tasks, and what enforcement is actually doing right now.
 *
 * Every figure on the right comes from the service: the enforcement plan, the
 * pending requests, and the Insight Log. None of it is typed in.
 */
import { useEffect, useState } from "react";
import {
  addTask,
  getEnforcementPlan,
  getInsightDaily,
  getSessions,
  getTasks,
  getUnlockRequests,
  patchTask,
  type EnforcementView,
  type InsightDay,
  type PomodoroSession,
  type Task,
  type UnlockRequest,
} from "../api";
import { Chip, Empty, Panel, Row } from "../components";
import { today } from "../time";
import { Timer, History } from "./Timer";
import { WhatNow } from "./WhatNow";

export function Now({ onTakeBreak, onPlan }: { onTakeBreak: () => void; onPlan: () => void }) {
  const [tasks, setTasks] = useState<Task[] | null>(null);
  const [plan, setPlan] = useState<EnforcementView | null>(null);
  const [requests, setRequests] = useState<UnlockRequest[] | null>(null);
  const [day, setDay] = useState<InsightDay | null>(null);
  const [draft, setDraft] = useState("");
  const [sessions, setSessions] = useState<PomodoroSession[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const date = today();

  async function refresh() {
    const [t, p, r, d, s] = await Promise.all([
      getTasks(date),
      getEnforcementPlan(),
      getUnlockRequests(),
      getInsightDaily(date, date),
      getSessions(date, date),
    ]);
    setTasks(t);
    setPlan(p);
    setRequests(r);
    setDay(d[0] ?? null);
    setSessions(s);
    setError(null);
  }

  useEffect(() => {
    const poll = () => refresh().catch(e => setError(e instanceof Error ? e.message : "Dashboard unavailable."));
    void poll();
    // Enforcement changes on its own at a window boundary, so the panel refreshes
    // rather than showing a figure that silently went stale.
    const timer = setInterval(() => void poll(), 15_000);
    return () => clearInterval(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [date]);

  const done = tasks?.filter((t) => t.status === "completed").length ?? 0;

  async function add() {
    const title = draft.trim();
    if (!title) return;
    setDraft("");
    await addTask(date, title);
    await refresh();
  }

  async function toggle(task: Task) {
    await patchTask(task.id, {
      status: task.status === "completed" ? "planned" : "completed",
    });
    await refresh();
  }

  return (
    <div className="dashboard">
      <div className="stack">
      <WhatNow onPlan={onPlan} />
      <Timer dashboard />
      <Panel
        title="Today — tasks"
        aside={<><button type="button" className="btn ghost" onClick={onTakeBreak}>Take a break</button>{tasks ? <Chip>{`${done} of ${tasks.length}`}</Chip> : null}</>}
      >
        {tasks === null ? (
          <Empty>Loading</Empty>
        ) : tasks.length === 0 ? (
          <Empty>Nothing planned yet</Empty>
        ) : (
          tasks.map((task) => (
            <div className="task-row" key={task.id}>
              <input type="checkbox" className="task-check" checked={task.status === "completed"} aria-label={`Complete ${task.title}`}
                onClick={() => void toggle(task)}
                readOnly />
              <span className={task.status === "completed" ? "task-title done" : "task-title"}>{task.title}</span>
              <Chip tone={task.status === "completed" ? "on" : "plain"}>
                {task.status === "completed" ? "Done" : "Open"}
              </Chip>
            </div>
          ))
        )}

        <div className="cluster" style={{ marginTop: 12, flexWrap: "nowrap" }}>
          <input
            id="new-task"
            className="input"
            placeholder="What are you doing next?"
            value={draft}
            onChange={(e) => setDraft(e.target.value)}
            onKeyDown={(e) => {
              if (e.key === "Enter") void add();
            }}
          />
          <button type="button" className="btn" onClick={() => void add()}>
            Add
          </button>
        </div>
      </Panel>
      {error && <p role="alert" className="error">{error}</p>}
      </div>

      <div className="stack">
        <Panel title="Enforcement — state">
          <Row k="BLOCKED NOW">
            <span className="num">{plan ? plan.blockedWebsites.length : "—"}</span>
          </Row>
          <Row k="SAFE SEARCH PINNED">
            <span className="num">{plan ? plan.safeSearchWebsites.length : "—"}</span>
          </Row>
          <Row k="PENDING REQUESTS">
            <span className="num">{requests ? requests.length : "—"}</span>
          </Row>
          <Row k="TAMPER EVENTS, TODAY">
            <span
              className="num"
              style={{ color: (day?.tamperEvents ?? 0) > 0 ? "var(--alert)" : undefined }}
            >
              {day ? day.tamperEvents : "—"}
            </span>
          </Row>
          <Row k="BLOCKS TRIGGERED, TODAY">
            <span className="num">{day ? day.blocksTriggered : "—"}</span>
          </Row>
        </Panel>

        <Panel title="Session log" footnote="Recorded, not scored">
          <History sessions={sessions} tasks={tasks ?? []} />
        </Panel>
        <Panel title="Blocked right now" footnote="From the live enforcement plan">
          {plan === null ? (
            <Empty>Loading</Empty>
          ) : plan.blockedWebsites.length === 0 ? (
            <Empty>Nothing is blocked</Empty>
          ) : (
            plan.blockedWebsites.slice(0, 8).map((site) => (
              <div className="row" key={site}>
                <span className="v" style={{ textAlign: "left" }}>
                  {site}
                </span>
                <Chip tone="stop">Closed</Chip>
              </div>
            ))
          )}
        </Panel>
      </div>
    </div>
  );
}
