/**
 * TODAY: one clear next action, not a dashboard.
 *
 * The hero answers "what now?" and starts it. Below it, the day as a timeline
 * (with the free stretches shown, so the shape of the day is visible) and the
 * tasks. Everything else is one click away, and at most one suggestion shows.
 */
import { useCallback, useEffect, useState } from "react";
import {
  addTask, draftPlan, finishSession, getEvents, getPlan, getRecurring, getRules, getTasks, patchTask, propose, savePlan,
  type CalendarEvent, type PlanBlock, type RecurringEvent, type RuleSetSnapshot, type Task,
} from "../api";
import { Dino } from "../mini/Dino";
import { describeList } from "../packs";
import { cue, fixedBlocks, mergeReplan, minutesOf, nowMinutes, replanStart, sessionMinutesFor, withGaps, type Slot } from "../plan";
import { dismissSuggestion, suggestionVisible, usePrefs, type Prefs } from "../prefs";
import { parseCapture } from "../quick";
import { secondsLeft, tinyStepFor, useNav, useService, useTick } from "../service";
import { classModeRules, suggestionsFor, type Suggestion } from "../suggestions";
import { today } from "../time";
import { Check, Icon, Modal, Pill, countdown, duration, greeting, hhmm, longDate, problem, useToast } from "../ui";

type Day = { tasks: Task[]; plan: PlanBlock[]; recurring: RecurringEvent[]; events: CalendarEvent[]; rules: RuleSetSnapshot | null };

export function Today() {
  const date = today();
  const prefs = usePrefs();
  const nav = useNav();
  const [day, setDay] = useState<Day | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [replanning, setReplanning] = useState(false);
  useTick(30_000);

  const load = useCallback(async () => {
    try {
      const [tasks, plan, recurring, events, rules] = await Promise.all([
        getTasks(date), getPlan(date), getRecurring(), getEvents(date, date), getRules().catch(() => null),
      ]);
      setDay({ tasks, plan, recurring, events, rules });
      setError(null);
    } catch (e) {
      setError(problem(e, "Today couldn't be loaded."));
    }
  }, [date]);

  useEffect(() => {
    void load();
    const timer = setInterval(() => void load(), 30_000);
    const onChange = () => void load();
    window.addEventListener("follow-through:tasks-changed", onChange);
    return () => { clearInterval(timer); window.removeEventListener("follow-through:tasks-changed", onChange); };
  }, [load]);

  const evening = new Date().getHours() >= 17;
  const offerReview = evening && prefs.reviewedOn !== date && (day?.tasks.length ?? 0) > 0;

  return (
    <div className="page">
      <header>
        <p className="eyebrow">{`${longDate()} · ${hhmm(new Date())}`}</p>
        <h1 className="page-title">{greeting()}</h1>
      </header>

      <WhatNow day={day} />

      <SuggestionCard day={day} onChanged={() => void load()} />

      {error && <p className="error-text" role="alert">{error}</p>}

      <div className="grid-2">
        <section aria-labelledby="timeline-title">
          <div className="section-head">
            <h2 id="timeline-title" className="section-title">Timeline</h2>
            {day && day.plan.length > 0 && <button type="button" className="btn quiet sm" onClick={() => setReplanning(true)}>Replan the rest of today</button>}
          </div>
          <Timeline day={day} prefs={prefs} />
        </section>

        <section aria-labelledby="tasks-title">
          <div className="section-head">
            <h2 id="tasks-title" className="section-title">Tasks</h2>
            {offerReview && <button type="button" className="btn quiet sm" onClick={nav.openReview}>End-of-day review</button>}
          </div>
          <Tasks tasks={day?.tasks ?? null} onChanged={() => void load()} />
        </section>
      </div>

      {replanning && day && <Replan saved={day.plan} prefs={prefs} onClose={() => setReplanning(false)} onSaved={() => { setReplanning(false); void load(); }} />}
    </div>
  );
}

/* ── What now? ─────────────────────────────────────────────────────────────── */

function WhatNow({ day }: { day: Day | null }) {
  const { running, focus, status, refresh } = useService();
  const nav = useNav();
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  useTick(1000);

  if (running) {
    const left = Math.max(0, secondsLeft(running));
    const total = running.plannedMinutes * 60;
    const started = new Date(running.startedAtUtc);
    const ends = new Date(started.getTime() + total * 1000);
    const held = focus?.activeUntilUtc ? new Date(focus.activeUntilUtc) : null;
    const task = day?.tasks.find(t => t.id === running.taskId);
    const block = day?.plan.find(b => b.taskId && b.taskId === running.taskId);
    const step = tinyStepFor(running.id);
    const work = running.phase === "work";

    async function stop() {
      setBusy(true);
      try {
        await finishSession(running!.id, left <= 0 ? "completed" : "abandoned");
        await refresh();
        toast(work && held && held > new Date() ? `Timer stopped. ${describeList(focus!.activePatterns)} stay blocked until ${hhmm(held)}.` : "Timer stopped.", "ok");
      } catch (e) {
        toast(problem(e, "The timer couldn't be stopped."), "error");
      } finally {
        setBusy(false);
      }
    }

    return (
      <section className={work ? "hero focusing" : "hero resting"} aria-label={work ? "Focus in progress" : "Break in progress"}>
        <div className="hero-focus-top">
          <span className="hero-kicker">{`${work ? "Focusing" : "On a break"} · ${hhmm(started)}–${hhmm(ends)}`}</span>
          {work && held && status?.enforcementActive && focus!.activePatterns.length > 0 &&
            <Pill>{`${describeList(focus!.activePatterns)} blocked until ${hhmm(held)}`}</Pill>}
        </div>
        <div className="hero-focus-body">
          <div>
            <h2 className="hero-title">{work ? (task?.title ?? block?.title ?? "Focus") : "Take a breath"}</h2>
            <p className="hero-sub">{work ? (step ? `First step: ${step}` : "One thing at a time.") : "Stretch, drink some water, look at something far away."}</p>
          </div>
          <span className="countdown" role="timer" aria-label={`${Math.ceil(left / 60)} minutes left`}>{countdown(left)}</span>
        </div>
        <div className="progress" aria-hidden="true"><i style={{ width: `${Math.min(100, (1 - left / total) * 100)}%` }} /></div>
        <div className="hero-actions">
          <button type="button" className="btn" disabled={busy} onClick={() => void stop()}>{work ? "Stop timer" : "End break"}</button>
          {work && held && <span className="small" style={{ opacity: 0.9 }}>{`Stopping early ends the timer. Blocking stays on until ${hhmm(held)}.`}</span>}
        </div>
      </section>
    );
  }

  if (day === null) {
    return <section className="hero" aria-busy="true"><p className="hero-kicker">What now?</p><h2 className="hero-title muted">Getting your day…</h2></section>;
  }

  const open = day.tasks.filter(t => t.status === "planned");
  const { current, next, untilNext } = cue(day.plan);
  const target = current?.kind === "focus" ? current : next;
  const until = (minutes: number) => hhmm(new Date(Date.now() + minutes * 60_000));
  const list = focus && status?.enforcementActive && focus.patterns.length ? describeList(focus.patterns) : null;

  // A plan, with a focus block on now or still to come.
  if (target) {
    const minutes = sessionMinutesFor(target);
    const startsIn = target === current ? "on now" : untilNext <= 0 ? "starting now" : `starts in ${duration(untilNext)}`;
    return (
      <section className="hero" aria-label="What now">
        <p className="hero-kicker">What now?</p>
        <h2 className="hero-title">{target.title}</h2>
        <p className="hero-sub">{`${target.start}–${target.end} · ${duration(minutesOf(target.end) - minutesOf(target.start))} focus · ${startsIn}`}</p>
        <div className="hero-actions">
          <button type="button" className="btn primary lg" onClick={() => nav.startFocus({ title: target.title, minutes, taskId: target.taskId, fixedMinutes: true })}>
            <Icon name="play" size={14} />Start
          </button>
          <span className="muted">{list ? `Starting now blocks ${list} until ${until(minutes)}` : "Starts a timer for this block"}</span>
        </div>
        <div className="hero-dino"><Dino /></div>
      </section>
    );
  }

  // A plan, all done.
  if (day.plan.length > 0) {
    const done = day.tasks.filter(t => t.status === "completed").length;
    return (
      <section className="hero plan" aria-label="What now">
        <p className="hero-kicker">What now?</p>
        <h2 className="hero-title">That's everything you planned.</h2>
        <p className="hero-sub">{done ? `${done} task${done === 1 ? "" : "s"} done today. Rest counts too.` : "Rest counts too."}</p>
        <div className="hero-actions">
          <button type="button" className="btn primary" onClick={nav.openReview}>Close the day</button>
          {open.length > 0 && <button type="button" className="btn" onClick={() => nav.go("plan", "day")}>Plan what's left</button>}
        </div>
        <div className="hero-dino"><Dino /></div>
      </section>
    );
  }

  // No plan yet.
  const first = open[0];
  return (
    <section className="hero plan" aria-label="What now">
      <p className="hero-kicker">What now?</p>
      <h2 className="hero-title">{open.length ? `${open.length} thing${open.length === 1 ? "" : "s"} on your mind. Let's fit them in.` : "Let's plan your day"}</h2>
      <p className="hero-sub">
        {day.recurring.length || day.events.length
          ? "Two minutes. Empty your head, check the estimates, accept a timeline. Your classes and events are already in."
          : "Two minutes. Empty your head, check the estimates, accept a timeline."}
      </p>
      <div className="hero-actions">
        <button type="button" className="btn primary lg" onClick={() => nav.go("plan", "day")}>Plan my day <span className="hint">· 2 min</span></button>
        <button type="button" className="btn quiet" onClick={() => nav.startFocus(first
          ? { title: first.title, minutes: 5, taskId: first.id }
          : { title: "Five minutes on something", minutes: 5 })}>
          {first ? `Or just start: 5 minutes on “${first.title}”` : "Or just start: 5 minutes on something"}
        </button>
      </div>
      <div className="hero-dino"><Dino /></div>
    </section>
  );
}

/* ── One suggestion at a time ──────────────────────────────────────────────── */

function SuggestionCard({ day, onChanged }: { day: Day | null; onChanged: () => void }) {
  const { focus } = useService();
  const prefs = usePrefs();
  const nav = useNav();
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  if (!day) return null;

  const shown: Suggestion | undefined = suggestionsFor({ focus, rules: day.rules?.rules ?? null, recurring: day.recurring })
    .find(s => suggestionVisible(prefs, s.id));
  if (!shown) return null;

  async function accept(s: Suggestion) {
    if (s.kind === "focus-list") { nav.go("focus"); return; }
    if (!day?.rules) return;
    const rules = classModeRules(day.rules.rules, day.recurring);
    if (!rules) return;
    setBusy(true);
    try {
      const result = await propose(rules, day.rules.version);
      if (result.status === "applied") {
        toast("Social media is now blocked during your classes.", "focus");
        dismissSuggestion(s.id, "never");
      } else if (result.status === "conflict") {
        toast("Your rules changed a moment ago. Try again.", "attention");
      } else {
        toast("That change wasn't accepted.", "attention");
      }
      onChanged();
    } catch (e) {
      toast(problem(e, "That couldn't be applied."), "error");
    } finally {
      setBusy(false);
    }
  }

  return (
    <aside className="suggestion" aria-label="A suggestion">
      <span className="kicker">✦ A suggestion for you</span>
      <p className="text">{shown.text}</p>
      <p className="why">{shown.why}</p>
      <div className="row">
        <button type="button" className="btn primary sm" disabled={busy} onClick={() => void accept(shown)}>{shown.accept}</button>
        <button type="button" className="btn sm" onClick={() => dismissSuggestion(shown.id, "later")}>Not now</button>
        <button type="button" className="btn quiet sm" onClick={() => { dismissSuggestion(shown.id, "never"); toast("Got it. That one won't come back.", "ok"); }}>Never</button>
      </div>
    </aside>
  );
}

/* ── Timeline ──────────────────────────────────────────────────────────────── */

function Timeline({ day, prefs }: { day: Day | null; prefs: Prefs }) {
  const nav = useNav();
  if (!day) return <div className="empty-soft">Loading…</div>;

  const blocks = day.plan.length ? day.plan : fixedBlocks(new Date(), day.recurring, day.events);
  const now = nowMinutes();
  const from = day.plan.length ? blocks[0]?.start ?? prefs.dayStart : (now > minutesOf(prefs.dayStart) ? replanStart(now) : prefs.dayStart);
  const to = blocks.length ? [...blocks].sort((a, b) => minutesOf(b.end) - minutesOf(a.end))[0].end : prefs.dayEnd;
  const slots: Slot[] = withGaps(blocks.filter(b => day.plan.length || minutesOf(b.end) > now), from, minutesOf(to) > minutesOf(prefs.dayEnd) ? to : prefs.dayEnd);

  if (slots.length === 0) {
    return <div className="empty-soft">Nothing fixed today. <button type="button" className="link-btn" onClick={() => nav.go("plan", "week")}>Add your classes</button></div>;
  }

  return (
    <ol className="timeline" aria-label="Today's timeline">
      {slots.map((s, i) => {
        const state = minutesOf(s.end) <= now ? "past" : minutesOf(s.start) <= now && s.kind === "focus" ? "now" : undefined;
        const length = minutesOf(s.end) - minutesOf(s.start);
        return (
          <li key={`${s.start}-${i}`} className="tl-row">
            <span className="tl-time">{s.start}</span>
            <div className="tl-block" data-kind={s.kind} data-state={state}>
              <span className="tl-title">{state === "now" ? `Now · ${s.title}` : s.kind === "free" ? (i === slots.length - 1 ? "Free for the evening" : `Free · ${duration(length)}`) : s.title}</span>
              <span className="tl-meta">{state === "now" ? `until ${s.end}` : s.kind === "event" ? `${s.start}–${s.end}` : s.kind === "free" ? "" : duration(length)}</span>
            </div>
          </li>
        );
      })}
    </ol>
  );
}

/* ── Tasks ─────────────────────────────────────────────────────────────────── */

function Tasks({ tasks, onChanged }: { tasks: Task[] | null; onChanged: () => void }) {
  const { sessions } = useService();
  const toast = useToast();
  const [draft, setDraft] = useState("");

  if (tasks === null) return <div className="empty-soft">Loading…</div>;

  const shown = tasks.filter(t => t.status === "planned" || t.status === "completed");
  const tracked = (id: string) => Math.round(sessions.filter(s => s.taskId === id && s.phase === "work" && s.endedAtUtc)
    .reduce((sum, s) => sum + (new Date(s.endedAtUtc!).getTime() - new Date(s.startedAtUtc).getTime()) / 60_000, 0));

  async function toggle(t: Task) {
    const done = t.status !== "completed";
    try {
      await patchTask(t.id, { status: done ? "completed" : "planned" });
      onChanged();
      if (done) toast(`Done: ${t.title}. Nice.`, "ok", { label: "Undo", run: () => void patchTask(t.id, { status: "planned" }).then(onChanged) });
    } catch (e) {
      toast(problem(e, "That task couldn't be updated."), "error");
    }
  }

  async function add() {
    const parsed = parseCapture(draft);
    if (!parsed) return;
    setDraft("");
    try {
      await addTask(parsed.date, parsed.title, parsed.minutes);
      onChanged();
      if (parsed.tomorrow) toast("Added to tomorrow.", "ok");
    } catch (e) {
      setDraft(draft);
      toast(problem(e, "That task couldn't be added."), "error");
    }
  }

  return (
    <div className="card tight">
      {shown.length === 0 ? (
        <p className="muted" style={{ padding: "8px 0" }}>Your tasks show up here after you plan, or add one below.</p>
      ) : (
        <div className="task-list">
          {shown.map(t => {
            const minutes = tracked(t.id);
            const meta = [
              t.estimateMinutes ? `Estimated ${duration(t.estimateMinutes)}` : null,
              minutes ? `tracked ${duration(minutes)}` : null,
              t.dueDate ? `Due ${dueLabel(t.dueDate)}` : null,
            ].filter(Boolean).join(" · ");
            return (
              <div key={t.id} className="task">
                <Check checked={t.status === "completed"} onChange={() => void toggle(t)} label={`Mark ${t.title} ${t.status === "completed" ? "not done" : "done"}`} />
                <div className="task-body">
                  <p className={t.status === "completed" ? "task-title done" : "task-title"}>{t.title}</p>
                  {meta && <p className="task-meta">{meta}</p>}
                </div>
              </div>
            );
          })}
        </div>
      )}
      <div className="row nowrap" style={{ marginTop: 12 }}>
        <input className="input" aria-label="Add a task" placeholder="Add a task · e.g. Read chapter 4 45m" value={draft}
          onChange={e => setDraft(e.target.value)} onKeyDown={e => { if (e.key === "Enter") void add(); }} />
        <button type="button" className="btn" disabled={!parseCapture(draft)} onClick={() => void add()}>Add</button>
      </div>
      <p className="note" style={{ marginTop: 8 }}>You decide when a task is finished. Time tracked never marks it done.</p>
    </div>
  );
}

export function dueLabel(date: string, now = new Date()): string {
  const d = new Date(`${date}T00:00:00`);
  const days = Math.round((d.getTime() - new Date(now.getFullYear(), now.getMonth(), now.getDate()).getTime()) / 86_400_000);
  if (days < 0) return `${-days} day${days === -1 ? "" : "s"} ago`;
  if (days === 0) return "today";
  if (days === 1) return "tomorrow";
  if (days < 7) return d.toLocaleDateString(undefined, { weekday: "short" });
  return d.toLocaleDateString(undefined, { day: "numeric", month: "short" });
}

/* ── Replan after an interruption ──────────────────────────────────────────── */

function Replan({ saved, prefs, onClose, onSaved }: { saved: PlanBlock[]; prefs: Prefs; onClose: () => void; onSaved: () => void }) {
  const toast = useToast();
  const from = replanStart();
  const [blocks, setBlocks] = useState<PlanBlock[] | null>(null);
  const [unplaced, setUnplaced] = useState<{ title: string; minutes: number }[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    void draftPlan(today(), {
      focusMinutes: prefs.focusMinutes,
      shortBreakMinutes: prefs.focusMinutes >= 50 ? 10 : 5,
      longBreakMinutes: prefs.focusMinutes >= 50 ? 20 : 15,
      dayStart: from,
      dayEnd: prefs.dayEnd,
      lunchStart: prefs.lunch && minutesOf(prefs.lunchStart) >= minutesOf(from) ? prefs.lunchStart : null,
    }).then(d => { setBlocks(mergeReplan(saved, d.blocks, from)); setUnplaced(d.unplaced); })
      .catch(e => setError(problem(e, "The rest of today couldn't be replanned.")));
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  async function accept() {
    if (!blocks) return;
    setBusy(true);
    try {
      await savePlan(today(), blocks);
      toast("Replanned. Pick up from here.", "ok");
      onSaved();
    } catch (e) {
      setError(problem(e, "The new plan couldn't be saved."));
    } finally {
      setBusy(false);
    }
  }

  const later = blocks?.filter(b => minutesOf(b.start) >= minutesOf(from)) ?? [];

  return (
    <Modal label="Replan the rest of today" onClose={onClose} wide>
      <div>
        <p className="modal-kicker">Something came up? That's normal.</p>
        <h2 className="modal-title">{`Here's the rest of today, from ${from}`}</h2>
      </div>
      {error && <p className="error-text" role="alert">{error}</p>}
      {!blocks && !error && <p className="muted">Fitting what's left…</p>}
      {blocks && (later.length === 0
        ? <p className="muted">Nothing left to fit today. Unfinished tasks can go to tomorrow in the end-of-day review.</p>
        : <ol className="timeline">{later.map((b, i) => (
            <li key={i} className="tl-row"><span className="tl-time">{b.start}</span>
              <div className="tl-block" data-kind={b.kind}><span className="tl-title">{b.title}</span><span className="tl-meta">{duration(minutesOf(b.end) - minutesOf(b.start))}</span></div>
            </li>))}
          </ol>)}
      {unplaced.length > 0 && <p className="note">{`Doesn't fit today: ${unplaced.map(u => u.title).join(", ")}. That's fine; it can go tomorrow.`}</p>}
      <div className="modal-actions">
        <button type="button" className="btn" onClick={onClose}>Keep the old plan</button>
        <button type="button" className="btn primary" disabled={!blocks || busy} onClick={() => void accept()}>{busy ? "Saving…" : "Use this plan"}</button>
      </div>
    </Modal>
  );
}
