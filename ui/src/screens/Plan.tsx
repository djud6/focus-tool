/**
 * PLAN: from a brain dump to a day you can follow, plus the week around it.
 *
 * "Plan my day" is three reviewable steps: dump everything, check the tasks and
 * estimates it found, then adjust a timeline and accept it. Nothing is saved until
 * the person says so at each step; intake and the draft plan are read-only on the
 * service, so this screen can be poked at freely. Generated plans never replace a
 * schedule silently (spec decision 2).
 */
import { useEffect, useMemo, useState } from "react";
import {
  addRecurring, addTask, draftPlan, getPlan, getTasks, readDump, savePlan,
  type EventDraft, type PlanBlock, type PlanDraft, type Task, type TaskDraft,
} from "../api";
import { mergeReplan, minutesOf, nowMinutes, replanStart } from "../plan";
import { setPrefs, usePrefs, type Prefs } from "../prefs";
import { parseCapture } from "../quick";
import { DAY_SHORT, type Day } from "../schedule";
import { useNav } from "../service";
import { toApiDate, today } from "../time";
import { Icon, Pill, Tabs, clockOf, duration, problem, useToast } from "../ui";
import { Deadlines, Import, Week } from "./PlanWeek";

type PlanTab = "day" | "week" | "import" | "deadlines";

export function Plan() {
  const nav = useNav();
  const tab = (["day", "week", "import", "deadlines"].includes(nav.tab ?? "") ? nav.tab : "day") as PlanTab;

  return (
    <div className="page">
      <header className="page-head">
        <div>
          <h1 className="page-title">Plan</h1>
          <p className="page-sub">A realistic day, around the things that don't move.</p>
        </div>
      </header>
      <Tabs label="Plan" value={tab} onChange={t => nav.go("plan", t)} tabs={[
        { id: "day", label: "Plan my day" },
        { id: "week", label: "Week" },
        { id: "import", label: "Import a timetable" },
        { id: "deadlines", label: "Deadlines" },
      ]} />
      {tab === "day" ? <PlanMyDay /> : tab === "week" ? <Week /> : tab === "import" ? <Import /> : <Deadlines />}
    </div>
  );
}

/* ── Plan my day ───────────────────────────────────────────────────────────── */

type Draft = TaskDraft & { key: number; tomorrow: boolean };
type EventPick = EventDraft & { key: number; keep: boolean };

let nextKey = 1;

export function PlanMyDay() {
  const prefs = usePrefs();
  const nav = useNav();
  const toast = useToast();
  const date = today();
  const [step, setStep] = useState<1 | 2 | 3>(1);
  const [text, setText] = useState("");
  const [drafts, setDrafts] = useState<Draft[]>([]);
  const [events, setEvents] = useState<EventPick[]>([]);
  const [notice, setNotice] = useState<string | null>(null);
  const [existing, setExisting] = useState<Task[]>([]);
  const [saved, setSaved] = useState<PlanBlock[]>([]);
  const [plan, setPlan] = useState<PlanDraft | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    void Promise.all([getTasks(date), getPlan(date)])
      .then(([t, p]) => { setExisting(t.filter(x => x.status === "planned")); setSaved(p); })
      .catch(() => undefined);
  }, [date]);

  async function read() {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      // "/tomorrow" lines are sorted out here, so every reader honours them the same way.
      const lines = text.split(/\r?\n/);
      const later = lines.filter(l => /\/tomorrow\b/i.test(l)).map(l => parseCapture(l)).filter(c => c !== null);
      const rest = lines.filter(l => !/\/tomorrow\b/i.test(l)).join("\n");
      const result = rest.trim() ? await readDump(rest) : { tasks: [], events: [], source: "lines", notice: null };
      const found: Draft[] = [
        ...result.tasks.map(t => ({ ...t, key: nextKey++, tomorrow: false })),
        ...later.map(c => ({ title: c.title, estimateMinutes: c.minutes, key: nextKey++, tomorrow: true })),
      ];
      // History says how long things really take; the person can still change each one.
      const scale = (m: number) => (prefs.estimateFactor ? Math.min(480, Math.round((m * prefs.estimateFactor) / 5) * 5) : m);
      setDrafts(found.map(d => ({ ...d, estimateMinutes: d.estimateMinutes ? scale(d.estimateMinutes) : prefs.focusMinutes })));
      setEvents(result.events.map(e => ({ ...e, key: nextKey++, keep: true })));
      setNotice(result.notice ?? null);
      if (found.length === 0 && result.events.length === 0) {
        setError("No tasks found. Try one thing per line.");
      } else {
        setStep(2);
        toast(`Found ${found.length} task${found.length === 1 ? "" : "s"}. Check the estimates.`, "ok");
      }
    } catch (e) {
      setError(problem(e, "That couldn't be read."));
    } finally {
      setBusy(false);
    }
  }

  async function layOut(p: Prefs = prefs) {
    const from = nowMinutes() > minutesOf(p.dayStart) ? replanStart() : p.dayStart;
    const d = await draftPlan(date, {
      focusMinutes: p.focusMinutes,
      shortBreakMinutes: p.focusMinutes >= 50 ? 10 : 5,
      longBreakMinutes: p.focusMinutes >= 50 ? 20 : 15,
      dayStart: from,
      dayEnd: p.dayEnd,
      lunchStart: p.lunch && minutesOf(p.lunchStart) >= minutesOf(from) ? p.lunchStart : null,
    });
    // An existing plan keeps what already happened; only the rest is redrawn.
    setPlan(saved.length ? { ...d, blocks: mergeReplan(saved, d.blocks, from) } : d);
  }

  async function confirmTasks() {
    setBusy(true);
    setError(null);
    try {
      const tomorrow = new Date();
      tomorrow.setDate(tomorrow.getDate() + 1);
      // In order, so the planner places them in the order they were written.
      for (const d of drafts) {
        if (!d.title.trim()) continue;
        await addTask(d.tomorrow ? toApiDate(tomorrow) : date, d.title.trim(), d.estimateMinutes, d.dueDate ?? null);
      }
      for (const e of events.filter(e => e.keep)) {
        await addRecurring({ title: e.title, day: e.day, start: e.start, end: e.end, notes: e.notes ?? null });
      }
      setDrafts([]);
      setEvents([]);
      setText("");
      window.dispatchEvent(new Event("follow-through:tasks-changed"));
      setExisting((await getTasks(date)).filter(x => x.status === "planned"));
      await layOut();
      setStep(3);
    } catch (e) {
      setError(problem(e, "Some tasks couldn't be saved."));
    } finally {
      setBusy(false);
    }
  }

  async function skipToTimeline() {
    setBusy(true);
    setError(null);
    try {
      await layOut();
      setStep(3);
    } catch (e) {
      setError(problem(e, "The day couldn't be laid out."));
    } finally {
      setBusy(false);
    }
  }

  async function changePrefs(patch: Partial<Prefs>) {
    setPrefs(patch);
    try {
      await layOut({ ...prefs, ...patch });
    } catch (e) {
      setError(problem(e, "The day couldn't be laid out."));
    }
  }

  const editDraft = (key: number, patch: Partial<Draft>) => setDrafts(ds => ds.map(x => (x.key === key ? { ...x, ...patch } : x)));

  return (
    <div className="stack" style={{ gap: 20 }}>
      <div className="row between">
        <Stepper step={step} onStep={s => { if (s < step) setStep(s); }} />
        <span className="muted small">About 2 minutes</span>
      </div>

      {error && <p className="error-text" role="alert">{error}</p>}

      {step === 1 && (
        <section className="stack" aria-label="Step 1 of 3">
          <div>
            <h2 className="section-title">What's on your mind?</h2>
            <p className="muted" style={{ marginTop: 4 }}>
              One thing per line, or just ramble. Add <code>/tomorrow</code> to anything that can wait. Times like <code>50m</code> or <code>1h30</code> help.
            </p>
          </div>
          <textarea className="input dump" aria-label="Brain dump" autoFocus value={text} onChange={e => setText(e.target.value)}
            placeholder={"finish the stats problem set\nessay outline for climate policy, due friday\nread ch 4 for psych 45m\nemail prof lee about the lab 10m\nlaundry /tomorrow"} />
          <div className="row between">
            <span className="note">
              {existing.length ? `${existing.length} task${existing.length === 1 ? " is" : "s are"} already on today and will be planned too. ` : ""}
              Have a timetable PDF? <button type="button" className="link-btn" onClick={() => nav.go("plan", "import")}>Import it</button>
            </span>
            <div className="row">
              {existing.length > 0 && !text.trim() && (
                <button type="button" className="btn" disabled={busy} onClick={() => void skipToTimeline()}>Plan what's already here</button>
              )}
              <button type="button" className="btn primary lg" disabled={busy || !text.trim()} onClick={() => void read()}>
                {busy ? "Reading…" : "Turn into tasks"}
              </button>
            </div>
          </div>
        </section>
      )}

      {step === 2 && (
        <section className="stack" aria-label="Review tasks">
          <div>
            <h2 className="section-title">Check the estimates</h2>
            <p className="muted" style={{ marginTop: 4 }}>Fix anything that's off. Nothing is saved until you continue.</p>
          </div>
          {notice && <div className="card attention tight" role="status">{notice}</div>}
          {prefs.estimateFactor && <p className="note">{`Estimates you gave are scaled by ${prefs.estimateFactor}×, from your history. Change it in Insights.`}</p>}
          <div className="card tight">
            {drafts.length === 0 ? <p className="muted">No tasks. Go back and add some, or continue with the events below.</p> : drafts.map((d, i) => (
              <div key={d.key} className="draft-row">
                <input className="input" aria-label={`Task ${i + 1}`} value={d.title} onChange={e => editDraft(d.key, { title: e.target.value })} />
                <div className="row nowrap">
                  {d.tomorrow && <Pill>Tomorrow</Pill>}
                  {d.dueDate && <Pill tone="attention">{`Due ${d.dueDate}`}</Pill>}
                </div>
                <div className="stepper-num" role="group" aria-label={`Estimate for task ${i + 1}`}>
                  <button type="button" aria-label="5 minutes less" onClick={() => editDraft(d.key, { estimateMinutes: Math.max(5, (d.estimateMinutes ?? 25) - 5) })}>−</button>
                  <span aria-live="polite">{duration(d.estimateMinutes ?? 25)}</span>
                  <button type="button" aria-label="5 minutes more" onClick={() => editDraft(d.key, { estimateMinutes: Math.min(480, (d.estimateMinutes ?? 25) + 5) })}>+</button>
                </div>
                <button type="button" className="btn icon" aria-label={`Remove task ${i + 1}`} onClick={() => setDrafts(ds => ds.filter(x => x.key !== d.key))}>
                  <Icon name="close" size={14} />
                </button>
              </div>
            ))}
          </div>
          {events.length > 0 && (
            <div className="card tight">
              <p className="card-title">Weekly events it found</p>
              <p className="note" style={{ marginBottom: 8 }}>Ticked ones are added to your week and planned around.</p>
              {events.map(e => (
                <label key={e.key} className="row nowrap" style={{ padding: "6px 0" }}>
                  <input type="checkbox" checked={e.keep} onChange={x => setEvents(es => es.map(y => (y.key === e.key ? { ...y, keep: x.target.checked } : y)))} />
                  <span style={{ flex: 1 }}>{e.title}</span>
                  <span className="muted small">{`${DAY_SHORT[e.day as Day] ?? e.day} ${e.start}–${e.end}`}</span>
                </label>
              ))}
            </div>
          )}
          <div className="row between">
            <span className="note">{`${drafts.filter(d => !d.tomorrow).length} for today · ${duration(drafts.filter(d => !d.tomorrow).reduce((s, d) => s + (d.estimateMinutes ?? 25), 0))} of work`}</span>
            <div className="row">
              <button type="button" className="btn" onClick={() => setStep(1)}>Back to brain dump</button>
              <button type="button" className="btn primary lg" disabled={busy || (drafts.length === 0 && !events.some(e => e.keep))} onClick={() => void confirmTasks()}>
                {busy ? "Saving…" : "Looks good, plan my day"}
              </button>
            </div>
          </div>
        </section>
      )}

      {step === 3 && plan && (
        <EditableTimeline plan={plan} setPlan={setPlan} prefs={prefs} onPrefs={p => void changePrefs(p)}
          onBack={() => setStep(1)} onAccepted={() => nav.go("today")} />
      )}
    </div>
  );
}

function Stepper({ step, onStep }: { step: 1 | 2 | 3; onStep: (s: 1 | 2 | 3) => void }) {
  const steps: [1 | 2 | 3, string][] = [[1, "Brain dump"], [2, "Review tasks"], [3, "Timeline"]];
  return (
    <ol className="stepper" aria-label="Steps" style={{ listStyle: "none", margin: 0, padding: 0 }}>
      {steps.map(([n, label], i) => (
        <li key={n} className="row nowrap" style={{ gap: 12 }}>
          {i > 0 && <span className="step-line" aria-hidden="true" />}
          <button type="button" className="step" data-state={n === step ? "current" : n < step ? "done" : "todo"}
            aria-current={n === step ? "step" : undefined} disabled={n > step} onClick={() => onStep(n)}>
            <i>{n < step ? "✓" : n}</i>{label}
          </button>
        </li>
      ))}
    </ol>
  );
}

/* ── Step 3: a timeline you can adjust ─────────────────────────────────────── */

const movable = (b: PlanBlock) => b.kind !== "event";

/**
 * Lengthens or shortens one block by `delta` minutes and moves what follows it,
 * up to the next fixed event. Returns null when that would run into the event or
 * past midnight, or leave the block under five minutes.
 */
export function resize(blocks: PlanBlock[], index: number, delta: number): PlanBlock[] | null {
  const out = blocks.map(b => ({ ...b }));
  const target = out[index];
  const newEnd = minutesOf(target.end) + delta;
  if (newEnd - minutesOf(target.start) < 5 || newEnd >= 24 * 60) return null;
  target.end = clockOf(newEnd);
  for (let i = index + 1; i < out.length; i++) {
    const b = out[i];
    if (!movable(b)) return minutesOf(out[i - 1].end) <= minutesOf(b.start) ? out : null;
    const end = minutesOf(b.end) + delta;
    if (end >= 24 * 60) return null;
    b.start = clockOf(minutesOf(b.start) + delta);
    b.end = clockOf(end);
  }
  return out;
}

/** Swaps what two focus blocks hold; their times stay, so nothing else moves. */
export function swapFocus(blocks: PlanBlock[], index: number, direction: -1 | 1): PlanBlock[] {
  let j = index + direction;
  while (j >= 0 && j < blocks.length && blocks[j].kind !== "focus") j += direction;
  if (j < 0 || j >= blocks.length) return blocks;
  const out = blocks.map(b => ({ ...b }));
  [out[index].title, out[j].title] = [out[j].title, out[index].title];
  [out[index].taskId, out[j].taskId] = [out[j].taskId, out[index].taskId];
  return out;
}

function EditableTimeline({ plan, setPlan, prefs, onPrefs, onBack, onAccepted }: {
  plan: PlanDraft; setPlan: (p: PlanDraft) => void; prefs: Prefs; onPrefs: (p: Partial<Prefs>) => void;
  onBack: () => void; onAccepted: () => void;
}) {
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  const blocks = plan.blocks;
  const now = nowMinutes();

  const summary = useMemo(() => {
    const focus = blocks.filter(b => b.kind === "focus");
    if (focus.length === 0) return "No focus blocks yet. Add tasks, or move the stop time later.";
    const minutes = focus.reduce((s, b) => s + minutesOf(b.end) - minutesOf(b.start), 0);
    const first = focus.find(b => minutesOf(b.end) > now) ?? focus[0];
    return `${focus.length} focus block${focus.length === 1 ? "" : "s"} · ${duration(minutes)} of focus · first at ${first.start}. Breaks come after each block.`;
  }, [blocks, now]);

  const apply = (next: PlanBlock[] | null, refusal: string) => {
    if (next) setPlan({ ...plan, blocks: next });
    else toast(refusal, "attention");
  };

  async function accept() {
    setBusy(true);
    try {
      await savePlan(today(), blocks);
      const first = blocks.find(b => b.kind === "focus" && minutesOf(b.end) > now);
      toast(first ? `Plan saved. First block at ${first.start}.` : "Plan saved.", "ok");
      onAccepted();
    } catch (e) {
      toast(problem(e, "The plan couldn't be saved."), "error");
    } finally {
      setBusy(false);
    }
  }

  const ghost = { border: 0, background: "transparent", color: "inherit" } as const;

  return (
    <section className="grid-2" aria-label="Timeline" style={{ gridTemplateColumns: "minmax(0, 1.6fr) minmax(260px, 1fr)" }}>
      <div className="card tight">
        <p className="note" style={{ marginBottom: 10 }}>Move, resize or remove blocks. Classes and events stay put.</p>
        {blocks.length === 0 ? <p className="muted">Nothing to lay out yet.</p> : (
          <ol className="timeline">
            {blocks.map((b, i) => {
              const past = minutesOf(b.end) <= now;
              return (
                <li key={`${b.start}-${i}`} className="tl-row">
                  <span className="tl-time">{b.start}</span>
                  <div className="tl-block" data-kind={b.kind} data-state={past ? "past" : undefined}>
                    <span className="tl-title">{b.title}</span>
                    <span className="tl-meta">{b.kind === "event" ? `${b.start}–${b.end} · fixed` : `${b.start}–${b.end}`}</span>
                    {b.kind === "focus" && !past && (
                      <span className="row nowrap" style={{ gap: 2 }}>
                        <button type="button" className="btn icon" aria-label={`Move ${b.title} earlier`} onClick={() => apply(swapFocus(blocks, i, -1), "")}><Icon name="up" size={14} /></button>
                        <button type="button" className="btn icon" aria-label={`Move ${b.title} later`} onClick={() => apply(swapFocus(blocks, i, 1), "")}><Icon name="down" size={14} /></button>
                        <button type="button" className="btn sm" style={ghost} aria-label={`10 minutes shorter: ${b.title}`}
                          onClick={() => apply(resize(blocks, i, -10), "A block can't be shorter than five minutes.")}>−10</button>
                        <button type="button" className="btn sm" style={ghost} aria-label={`10 minutes longer: ${b.title}`}
                          onClick={() => apply(resize(blocks, i, 10), "That would run into something fixed.")}>+10</button>
                      </span>
                    )}
                    {movable(b) && !past && (
                      <button type="button" className="btn icon" aria-label={`Remove ${b.title} at ${b.start}`}
                        onClick={() => setPlan({ ...plan, blocks: blocks.filter((_, j) => j !== i) })}><Icon name="close" size={14} /></button>
                    )}
                  </div>
                </li>
              );
            })}
          </ol>
        )}
      </div>

      <div className="stack">
        <div className="card tight">
          <p className="card-title">Doesn't fit today</p>
          {plan.unplaced.length === 0
            ? <p className="muted">Everything fits. Nice.</p>
            : <>
                <ul className="steps-list">{plan.unplaced.map(u => <li key={u.taskId}>{`${u.title} · ${duration(u.minutes)}`}</li>)}</ul>
                <p className="note" style={{ marginTop: 6 }}>That's fine. These stay on your list for the end-of-day review.</p>
              </>}
        </div>
        <div className="card soft tight"><p>{summary}</p></div>
        <div className="card tight stack-sm">
          <div className="row between">
            <span className="small">Focus blocks</span>
            <div className="segmented" role="group" aria-label="Focus block length">
              {([25, 50] as const).map(m => <button key={m} type="button" aria-pressed={prefs.focusMinutes === m} onClick={() => onPrefs({ focusMinutes: m })}>{`${m} min`}</button>)}
            </div>
          </div>
          <div className="row between"><span className="small">Lunch at</span>
            <span className="row nowrap">
              <input type="checkbox" aria-label="Plan a lunch break" checked={prefs.lunch} onChange={e => onPrefs({ lunch: e.target.checked })} />
              <input className="input time" type="time" aria-label="Lunch at" disabled={!prefs.lunch} value={prefs.lunchStart} onChange={e => onPrefs({ lunchStart: e.target.value })} />
            </span>
          </div>
          <div className="row between"><span className="small">Stop at</span>
            <input className="input time" type="time" aria-label="Stop at" value={prefs.dayEnd} onChange={e => onPrefs({ dayEnd: e.target.value })} />
          </div>
        </div>
        <button type="button" className="btn primary lg" disabled={busy} onClick={() => void accept()}>{busy ? "Saving…" : "Accept plan"}</button>
        <button type="button" className="btn quiet" onClick={onBack}>Back to the brain dump</button>
      </div>
    </section>
  );
}
