/**
 * PLAN — from a brain dump to a day you can follow.
 *
 * Three steps, each reviewable: dump everything, check the tasks it found, then lay
 * out the day. Nothing is saved until the person says so: intake and the draft plan
 * are both read-only on the service, so this screen can be poked at freely.
 *
 * Which reader turned the dump into tasks is the service's business. Today it is a
 * line reader; an AI reader slots in behind the same call without this screen
 * changing.
 */
import { useEffect, useState } from "react";
import {
  addRecurring,
  addTask,
  deleteRecurring,
  draftPlan,
  getPlan,
  getRecurring,
  getTasks,
  patchTask,
  readDump,
  savePlan,
  ServiceError,
  type PlanBlock,
  type PlanDraft,
  type PlanSettings,
  type RecurringEvent,
  type Task,
  type TaskDraft,
} from "../api";
import { Chip, Empty, Panel } from "../components";
import { DAYS, DAY_SHORT, type Day } from "../schedule";
import { today } from "../time";

const SETTINGS_KEY = "follow-through.plan-settings";

type Prefs = { focusMinutes: number; lunch: boolean; lunchStart: string; dayEnd: string };

const DEFAULT_PREFS: Prefs = { focusMinutes: 25, lunch: true, lunchStart: "12:30", dayEnd: "22:00" };

function loadPrefs(): Prefs {
  try {
    return { ...DEFAULT_PREFS, ...JSON.parse(localStorage.getItem(SETTINGS_KEY) ?? "{}") };
  } catch {
    return DEFAULT_PREFS;
  }
}

function savePrefs(prefs: Prefs) {
  try {
    localStorage.setItem(SETTINGS_KEY, JSON.stringify(prefs));
  } catch {
    // A remembered preference is a convenience; the defaults are fine without it.
  }
}

const message = (e: unknown, fallback: string) => (e instanceof ServiceError ? e.message : fallback);

export function Plan() {
  const date = today();
  const [tasks, setTasks] = useState<Task[] | null>(null);
  const [saved, setSaved] = useState<PlanBlock[] | null>(null);
  const [problem, setProblem] = useState<string | null>(null);

  async function refresh() {
    try {
      const [t, p] = await Promise.all([getTasks(date), getPlan(date)]);
      setTasks(t);
      setSaved(p);
    } catch (e) {
      setProblem(message(e, "Could not load today."));
    }
  }

  useEffect(() => {
    void refresh();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [date]);

  const open = tasks?.filter(t => t.status === "planned") ?? [];

  return (
    <div className="stack">
      {problem && <p className="prose" style={{ color: "var(--alert)", margin: 0 }}>{problem}</p>}
      <div className="screen-split">
        <div className="stack">
          <Dump date={date} onAdded={() => void refresh()} />
          <TodayTasks tasks={tasks} onChanged={() => void refresh()} />
        </div>
        <div className="stack">
          <Day date={date} saved={saved} openCount={open.length} onSaved={() => void refresh()} />
          <Classes />
        </div>
      </div>
    </div>
  );
}

/* ── Step 1: dump ──────────────────────────────────────────────────────────── */

function Dump({ date, onAdded }: { date: string; onAdded: () => void }) {
  const [text, setText] = useState("");
  const [drafts, setDrafts] = useState<TaskDraft[] | null>(null);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  async function read() {
    setBusy(true);
    setProblem(null);
    try {
      const result = await readDump(text);
      setDrafts(result.tasks);
      if (result.tasks.length === 0) setProblem("No tasks found. Put one thing per line.");
    } catch (e) {
      setProblem(message(e, "Could not read that."));
    } finally {
      setBusy(false);
    }
  }

  async function addAll() {
    if (!drafts) return;
    setBusy(true);
    setProblem(null);
    try {
      // In order, so the planner places them in the order they were written.
      for (const d of drafts) {
        if (d.title.trim()) await addTask(date, d.title.trim(), d.estimateMinutes);
      }
      setDrafts(null);
      setText("");
      onAdded();
    } catch (e) {
      setProblem(message(e, "Some tasks could not be added."));
      onAdded();
    } finally {
      setBusy(false);
    }
  }

  const edit = (i: number, next: TaskDraft | null) =>
    setDrafts(current => current && (next ? current.map((d, j) => (j === i ? next : d)) : current.filter((_, j) => j !== i)));

  return (
    <Panel title={drafts ? "Check your tasks" : "Brain dump"}
      footnote={drafts ? "Fix anything that's off. Nothing is saved until you add them." : "One thing per line. Add a time like 50m or 1h30 if you know it."}>
      {drafts === null ? (
        <>
          <textarea className="input dump" rows={8} aria-label="Brain dump" value={text}
            placeholder={"Essay intro 50m\nEmail professor 10m\nRead chapter 3 1h30\nLaundry"}
            onChange={e => setText(e.target.value)} />
          <div className="cluster" style={{ marginTop: 10 }}>
            <button type="button" className="btn" disabled={busy || !text.trim()} onClick={() => void read()}>
              {busy ? "Reading" : "Turn into tasks"}
            </button>
          </div>
        </>
      ) : (
        <>
          {drafts.length === 0 ? <Empty>Nothing left.</Empty> : drafts.map((d, i) => (
            <div key={i} className="cluster draft-row">
              <input className="input" aria-label={`Task ${i + 1}`} value={d.title}
                onChange={e => edit(i, { ...d, title: e.target.value })} />
              <input className="input" aria-label={`Minutes for task ${i + 1}`} type="number" min={5} max={480}
                placeholder="25" style={{ width: 80 }} value={d.estimateMinutes ?? ""}
                onChange={e => edit(i, { ...d, estimateMinutes: e.target.value ? Number(e.target.value) : null })} />
              <span className="dim">min</span>
              <button type="button" className="btn ghost" aria-label={`Remove task ${i + 1}`} onClick={() => edit(i, null)}>×</button>
            </div>
          ))}
          <div className="cluster" style={{ marginTop: 10 }}>
            <button type="button" className="btn" disabled={busy || drafts.length === 0} onClick={() => void addAll()}>
              {busy ? "Adding" : `Add ${drafts.length} to today`}
            </button>
            <button type="button" className="btn ghost" disabled={busy} onClick={() => setDrafts(null)}>Back</button>
          </div>
        </>
      )}
      {problem && <p className="prose" style={{ margin: "8px 0 0", color: "var(--amber)" }}>{problem}</p>}
    </Panel>
  );
}

/* ── Today's tasks ─────────────────────────────────────────────────────────── */

function TodayTasks({ tasks, onChanged }: { tasks: Task[] | null; onChanged: () => void }) {
  const open = tasks?.filter(t => t.status === "planned") ?? [];
  const total = open.reduce((sum, t) => sum + (t.estimateMinutes ?? 25), 0);

  async function estimate(task: Task, value: string) {
    const minutes = Number(value);
    if (!value || !Number.isFinite(minutes) || minutes === (task.estimateMinutes ?? 0)) return;
    await patchTask(task.id, { estimateMinutes: Math.max(0, Math.min(1440, Math.round(minutes))) });
    onChanged();
  }

  return (
    <Panel title="Today's tasks" aside={<Chip>{`${Math.floor(total / 60)}h ${total % 60}m`}</Chip>}
      footnote="Planned in this order. Tasks with no time get one focus block.">
      {tasks === null ? <Empty>Loading</Empty> : open.length === 0 ? <Empty>No tasks yet. Start with a brain dump.</Empty> :
        open.map(t => (
          <div key={t.id} className="row">
            <span className="v" style={{ textAlign: "left" }}>{t.title}</span>
            <span className="cluster" style={{ flexWrap: "nowrap" }}>
              <input className="input" type="number" min={5} max={480} style={{ width: 72 }} aria-label={`Minutes for ${t.title}`}
                defaultValue={t.estimateMinutes ?? ""} placeholder="25" onBlur={e => void estimate(t, e.target.value)} />
              <span className="dim">min</span>
            </span>
          </div>
        ))}
    </Panel>
  );
}

/* ── Step 3: the day ───────────────────────────────────────────────────────── */

function Day({ date, saved, openCount, onSaved }: { date: string; saved: PlanBlock[] | null; openCount: number; onSaved: () => void }) {
  const [prefs, setPrefs] = useState<Prefs>(loadPrefs);
  const [draft, setDraft] = useState<PlanDraft | null>(null);
  const [busy, setBusy] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const update = (next: Partial<Prefs>) => {
    const merged = { ...prefs, ...next };
    setPrefs(merged);
    savePrefs(merged);
  };

  async function plan() {
    setBusy(true);
    setProblem(null);
    const settings: PlanSettings = {
      focusMinutes: prefs.focusMinutes,
      shortBreakMinutes: prefs.focusMinutes >= 50 ? 10 : 5,
      longBreakMinutes: prefs.focusMinutes >= 50 ? 20 : 15,
      dayEnd: prefs.dayEnd,
      lunchStart: prefs.lunch ? prefs.lunchStart : null,
    };
    try {
      setDraft(await draftPlan(date, settings));
    } catch (e) {
      setProblem(message(e, "Could not plan the day."));
    } finally {
      setBusy(false);
    }
  }

  async function accept() {
    if (!draft) return;
    setBusy(true);
    try {
      await savePlan(date, draft.blocks);
      setDraft(null);
      onSaved();
    } catch (e) {
      setProblem(message(e, "Could not save the plan."));
    } finally {
      setBusy(false);
    }
  }

  const shown = draft?.blocks ?? saved ?? [];
  const focusMinutes = shown.filter(b => b.kind === "focus").length;

  return (
    <Panel title={draft ? "Your day (draft)" : "Your day"}
      aside={shown.length ? <Chip tone={draft ? "warn" : "on"}>{`${focusMinutes} focus blocks`}</Chip> : undefined}
      footnote={draft ? "Remove anything you don't want, then use the plan." : "The mini timer reminds you before each focus block."}>
      <div className="cluster plan-prefs">
        <span className="label">Focus</span>
        {[25, 50].map(m => (
          <button key={m} type="button" className={prefs.focusMinutes === m ? "btn" : "btn ghost"}
            aria-pressed={prefs.focusMinutes === m} onClick={() => update({ focusMinutes: m })}>{m}m</button>
        ))}
        <label className="cluster" style={{ flexWrap: "nowrap" }}>
          <input type="checkbox" checked={prefs.lunch} onChange={e => update({ lunch: e.target.checked })} />
          <span className="label">Lunch</span>
          <input className="input" type="time" style={{ width: 110 }} disabled={!prefs.lunch} aria-label="Lunch at"
            value={prefs.lunchStart} onChange={e => update({ lunchStart: e.target.value })} />
        </label>
        <label className="cluster" style={{ flexWrap: "nowrap" }}>
          <span className="label">Stop at</span>
          <input className="input" type="time" style={{ width: 110 }} aria-label="Stop at"
            value={prefs.dayEnd} onChange={e => update({ dayEnd: e.target.value })} />
        </label>
      </div>

      {shown.length === 0 ? (
        <Empty>{openCount === 0 ? "Add some tasks first, then plan your day." : "No plan yet for today."}</Empty>
      ) : (
        <ol className="plan-timeline">
          {shown.map((b, i) => (
            <li key={`${b.start}-${i}`} className="plan-block" data-kind={b.kind}>
              <span className="plan-time">{b.start}–{b.end}</span>
              <span className="plan-title">{b.title}</span>
              {draft && (b.kind === "focus" || b.kind === "break") && (
                <button type="button" className="btn ghost" aria-label={`Remove ${b.title} at ${b.start}`}
                  onClick={() => setDraft({ ...draft, blocks: draft.blocks.filter((_, j) => j !== i) })}>×</button>
              )}
            </li>
          ))}
        </ol>
      )}

      {draft && draft.unplaced.length > 0 && (
        <p className="prose" style={{ margin: "10px 0 0", color: "var(--amber)" }}>
          {`Didn't fit today: ${draft.unplaced.map(u => `${u.title} (${u.minutes}m)`).join(", ")}. That's fine; it can go tomorrow.`}
        </p>
      )}

      <div className="cluster" style={{ marginTop: 12 }}>
        {draft ? (
          <>
            <button type="button" className="btn" disabled={busy} onClick={() => void accept()}>Use this plan</button>
            <button type="button" className="btn ghost" disabled={busy} onClick={() => setDraft(null)}>Discard</button>
          </>
        ) : (
          <button type="button" className="btn" disabled={busy || openCount === 0} onClick={() => void plan()}>
            {busy ? "Planning" : saved?.length ? "Re-plan from now" : "Plan my day"}
          </button>
        )}
      </div>
      {problem && <p className="prose" style={{ margin: "8px 0 0", color: "var(--alert)" }}>{problem}</p>}
    </Panel>
  );
}

/* ── Classes and other weekly events ──────────────────────────────────────── */

function Classes() {
  const [events, setEvents] = useState<RecurringEvent[] | null>(null);
  const [title, setTitle] = useState("");
  const [day, setDay] = useState<Day>("monday");
  const [start, setStart] = useState("09:00");
  const [end, setEnd] = useState("10:00");
  const [problem, setProblem] = useState<string | null>(null);

  const refresh = () => void getRecurring().then(setEvents).catch(e => setProblem(message(e, "Could not load classes.")));

  useEffect(refresh, []);

  async function add() {
    setProblem(null);
    try {
      await addRecurring({ title: title.trim(), day, start, end });
      setTitle("");
      refresh();
    } catch (e) {
      setProblem(message(e, "Could not add that."));
    }
  }

  return (
    <Panel title="Classes and weekly events" aside={<Chip>{`${events?.length ?? 0}`}</Chip>}
      footnote="Repeats every week. Plans work around these.">
      {events === null ? <Empty>Loading</Empty> : events.length === 0 ? <Empty>None yet.</Empty> :
        DAYS.filter(d => events.some(e => e.day === d)).map(d => (
          <div key={d} className="row">
            <span className="k">{DAY_SHORT[d]}</span>
            <span className="cluster" style={{ justifyContent: "flex-end" }}>
              {events.filter(e => e.day === d).map(e => (
                <button key={e.id} type="button" className="btn ghost" title="Remove"
                  onClick={() => void deleteRecurring(e.id).then(refresh)}>
                  {`${e.start}–${e.end} ${e.title} ×`}
                </button>
              ))}
            </span>
          </div>
        ))}
      <div className="cluster" style={{ marginTop: 12 }}>
        <input className="input" placeholder="COMP2 lecture" aria-label="Class name" value={title}
          onChange={e => setTitle(e.target.value)} style={{ maxWidth: 200 }} />
        <select className="input" aria-label="Day" value={day} onChange={e => setDay(e.target.value as Day)} style={{ width: 90 }}>
          {DAYS.map(d => <option key={d} value={d}>{DAY_SHORT[d]}</option>)}
        </select>
        <input className="input" type="time" aria-label="Starts" value={start} onChange={e => setStart(e.target.value)} style={{ width: 110 }} />
        <input className="input" type="time" aria-label="Ends" value={end} onChange={e => setEnd(e.target.value)} style={{ width: 110 }} />
        <button type="button" className="btn" disabled={!title.trim()} onClick={() => void add()}>Add</button>
      </div>
      {problem && <p className="prose" style={{ margin: "8px 0 0", color: "var(--alert)" }}>{problem}</p>}
    </Panel>
  );
}
