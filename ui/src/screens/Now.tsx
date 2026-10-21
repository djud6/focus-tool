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
  getTasks,
  getUnlockRequests,
  patchTask,
  type EnforcementView,
  type InsightDay,
  type Task,
  type UnlockRequest,
} from "../api";
import { Chip, Empty, Panel, Row } from "../components";
import { today } from "../time";

export function Now({ onTakeBreak }: { onTakeBreak: () => void }) {
  const [tasks, setTasks] = useState<Task[] | null>(null);
  const [plan, setPlan] = useState<EnforcementView | null>(null);
  const [requests, setRequests] = useState<UnlockRequest[] | null>(null);
  const [day, setDay] = useState<InsightDay | null>(null);
  const [draft, setDraft] = useState("");
  const date = today();

  async function refresh() {
    const [t, p, r, d] = await Promise.all([
      getTasks(date),
      getEnforcementPlan(),
      getUnlockRequests(),
      getInsightDaily(date, date),
    ]);
    setTasks(t);
    setPlan(p);
    setRequests(r);
    setDay(d[0] ?? null);
  }

  useEffect(() => {
    void refresh();
    // Enforcement changes on its own at a window boundary, so the panel refreshes
    // rather than showing a figure that silently went stale.
    const timer = setInterval(() => void refresh(), 15_000);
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
    <div className="screen-split">
      <Panel
        title="Today — tasks"
        aside={<><button type="button" onClick={onTakeBreak}>Take a break</button>{tasks ? <Chip>{`${done} of ${tasks.length}`}</Chip> : null}</>}
      >
        {tasks === null ? (
          <Empty>Loading</Empty>
        ) : tasks.length === 0 ? (
          <Empty>Nothing planned yet</Empty>
        ) : (
          tasks.map((task) => (
            <div className="row" key={task.id}>
              <button
                type="button"
                onClick={() => void toggle(task)}
                style={{
                  background: "none",
                  border: 0,
                  padding: 0,
                  cursor: "pointer",
                  textAlign: "left",
                  font: "inherit",
                  color: task.status === "completed" ? "var(--text-4)" : "var(--text-0)",
                  textDecoration: task.status === "completed" ? "line-through" : "none",
                }}
              >
                {task.title}
              </button>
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
