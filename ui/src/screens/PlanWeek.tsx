/**
 * The week around a day: weekly events and one-offs, a timetable read from a PDF,
 * and deadlines set against the time actually free before them.
 */
import { useCallback, useEffect, useRef, useState } from "react";
import {
  addEvent, addRecurring, addTask, deleteEvent, deleteRecurring, getAiStatus, getEvents, getPlan, getRecurring, getRules, getTasks, propose, readDump,
  type AiIntakeStatus, type CalendarEvent, type EventDraft, type IntakeAttachment, type PlanBlock, type RecurringEvent, type Task, type TaskDraft,
} from "../api";
import { fixedBlocks, minutesOf, nowMinutes, weekdayOf } from "../plan";
import { dismissSuggestion, suggestionVisible, usePrefs, type Prefs } from "../prefs";
import { DAYS, DAY_SHORT, type Day } from "../schedule";
import { useNav } from "../service";
import { classModeRules } from "../suggestions";
import { toApiDate, today } from "../time";
import { Icon, Pill, duration, problem, useToast } from "../ui";
import { dueLabel } from "./Today";

/** Monday of this week, then the six days after it. */
function thisWeek(now = new Date()): Date[] {
  const monday = new Date(now.getFullYear(), now.getMonth(), now.getDate() - ((now.getDay() + 6) % 7));
  return Array.from({ length: 7 }, (_, i) => new Date(monday.getFullYear(), monday.getMonth(), monday.getDate() + i));
}

/** Open tasks from today on. Tasks belong to a date, so this asks for the next two weeks. */
export async function openTasksAhead(days = 14): Promise<Task[]> {
  const dates = Array.from({ length: days }, (_, i) => { const d = new Date(); d.setDate(d.getDate() + i); return toApiDate(d); });
  const lists = await Promise.all(dates.map(d => getTasks(d)));
  const open = lists.flat().filter(t => t.status === "planned");
  return open.filter((t, i) => open.findIndex(x => x.id === t.id) === i);
}

/* ── Week ──────────────────────────────────────────────────────────────────── */

export function Week() {
  const toast = useToast();
  const days = thisWeek();
  const [recurring, setRecurring] = useState<RecurringEvent[] | null>(null);
  const [events, setEvents] = useState<CalendarEvent[]>([]);
  const [plans, setPlans] = useState<Record<string, PlanBlock[]>>({});
  const [tasks, setTasks] = useState<Task[]>([]);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const from = toApiDate(days[0]), to = toApiDate(days[6]);
      const [r, e, t, ...p] = await Promise.all([getRecurring(), getEvents(from, to), openTasksAhead(), ...days.map(d => getPlan(toApiDate(d)))]);
      setRecurring(r);
      setEvents(e);
      setTasks(t);
      setPlans(Object.fromEntries(days.map((d, i) => [toApiDate(d), p[i]])));
      setError(null);
    } catch (e) {
      setError(problem(e, "Your week couldn't be loaded."));
    }
  // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => { void load(); }, [load]);

  return (
    <div className="stack">
      {error && <p className="error-text" role="alert">{error}</p>}
      <div className="week" aria-label="This week">
        {days.map(d => {
          const key = toApiDate(d);
          const fixed = fixedBlocks(d, recurring ?? [], events.filter(e => toApiDate(new Date(e.startsAt)) === key));
          const focus = (plans[key] ?? []).filter(b => b.kind === "focus");
          const due = tasks.filter(t => t.dueDate === key);
          return (
            <div key={key} className="week-day" data-today={key === today()}>
              <h4>{d.toLocaleDateString(undefined, { weekday: "short", day: "numeric" })}</h4>
              {fixed.map((b, i) => <div key={i} className="week-event"><b>{b.title}</b><span>{`${b.start}–${b.end}`}</span></div>)}
              {focus.length > 0 && <div className="week-event focus"><b>{`${focus.length} focus block${focus.length === 1 ? "" : "s"}`}</b><span>{duration(focus.reduce((s, b) => s + minutesOf(b.end) - minutesOf(b.start), 0))}</span></div>}
              {due.map(t => <div key={t.id} className="week-event deadline"><b>{t.title}</b><span>Due</span></div>)}
              {fixed.length === 0 && focus.length === 0 && due.length === 0 && <span className="note">Open</span>}
            </div>
          );
        })}
      </div>

      <div className="grid-2">
        <WeeklyEvents recurring={recurring} onChanged={() => void load()} />
        <OneOffEvent events={events} onChanged={() => void load()} toast={toast} />
      </div>
    </div>
  );
}

function WeeklyEvents({ recurring, onChanged }: { recurring: RecurringEvent[] | null; onChanged: () => void }) {
  const toast = useToast();
  const [title, setTitle] = useState("");
  const [day, setDay] = useState<Day>("monday");
  const [start, setStart] = useState("09:00");
  const [end, setEnd] = useState("10:00");

  async function add() {
    if (!title.trim() || minutesOf(end) <= minutesOf(start)) return;
    try {
      await addRecurring({ title: title.trim(), day, start, end });
      setTitle("");
      toast(`${title.trim()} added to every ${DAY_SHORT[day]}.`, "ok");
      onChanged();
    } catch (e) {
      toast(problem(e, "That couldn't be added."), "error");
    }
  }

  async function remove(e: RecurringEvent) {
    try {
      await deleteRecurring(e.id);
      toast(`${e.title} removed.`, "ok", { label: "Undo", run: () => void addRecurring({ title: e.title, day: e.day, start: e.start, end: e.end, notes: e.notes ?? null }).then(onChanged) });
      onChanged();
    } catch (x) {
      toast(problem(x, "That couldn't be removed."), "error");
    }
  }

  return (
    <section className="card stack-sm" aria-labelledby="weekly-title">
      <h2 id="weekly-title" className="card-title">Classes and weekly events</h2>
      <p className="note">Repeat every week. Plans fit around them.</p>
      {recurring === null ? <p className="muted">Loading…</p> : recurring.length === 0 ? <p className="muted">None yet.</p> : (
        <div className="task-list">
          {DAYS.flatMap(d => recurring.filter(e => e.day === d)).map(e => (
            <div key={e.id} className="task" style={{ alignItems: "center" }}>
              <span className="pill">{DAY_SHORT[e.day as Day]}</span>
              <span className="task-body">{e.title}<span className="task-meta">{` · ${e.start}–${e.end}`}</span></span>
              <button type="button" className="btn icon" aria-label={`Remove ${e.title} on ${DAY_SHORT[e.day as Day]}`} onClick={() => void remove(e)}><Icon name="trash" size={14} /></button>
            </div>
          ))}
        </div>
      )}
      <div className="row" style={{ marginTop: 8 }}>
        <input className="input" style={{ flex: "1 1 160px" }} aria-label="Event name" placeholder="CS 220 Lecture" value={title} onChange={e => setTitle(e.target.value)} />
        <select className="input" style={{ width: 92 }} aria-label="Day" value={day} onChange={e => setDay(e.target.value as Day)}>
          {DAYS.map(d => <option key={d} value={d}>{DAY_SHORT[d]}</option>)}
        </select>
        <input className="input time" type="time" aria-label="Starts" value={start} onChange={e => setStart(e.target.value)} />
        <input className="input time" type="time" aria-label="Ends" value={end} onChange={e => setEnd(e.target.value)} />
        <button type="button" className="btn" disabled={!title.trim() || minutesOf(end) <= minutesOf(start)} onClick={() => void add()}>Add</button>
      </div>
    </section>
  );
}

function OneOffEvent({ events, onChanged, toast }: { events: CalendarEvent[]; onChanged: () => void; toast: ReturnType<typeof useToast> }) {
  const [title, setTitle] = useState("");
  const [date, setDate] = useState(today());
  const [start, setStart] = useState("14:00");
  const [end, setEnd] = useState("15:00");

  async function add() {
    if (!title.trim() || minutesOf(end) <= minutesOf(start)) return;
    try {
      await addEvent({ title: title.trim(), startsAt: new Date(`${date}T${start}:00`).toISOString(), endsAt: new Date(`${date}T${end}:00`).toISOString() });
      setTitle("");
      toast("Event added.", "ok");
      onChanged();
    } catch (e) {
      toast(problem(e, "That couldn't be added."), "error");
    }
  }

  return (
    <section className="card stack-sm" aria-labelledby="oneoff-title">
      <h2 id="oneoff-title" className="card-title">One-off events this week</h2>
      <p className="note">Appointments, exams, a shift at work.</p>
      {events.length === 0 ? <p className="muted">None this week.</p> : (
        <div className="task-list">
          {events.map(e => (
            <div key={e.id} className="task" style={{ alignItems: "center" }}>
              <span className="task-body">{e.title}<span className="task-meta">{` · ${new Date(e.startsAt).toLocaleString(undefined, { weekday: "short", hour: "2-digit", minute: "2-digit" })}`}</span></span>
              <button type="button" className="btn icon" aria-label={`Remove ${e.title}`} onClick={() => void deleteEvent(e.id).then(onChanged)}><Icon name="trash" size={14} /></button>
            </div>
          ))}
        </div>
      )}
      <div className="row" style={{ marginTop: 8 }}>
        <input className="input" style={{ flex: "1 1 160px" }} aria-label="One-off event name" placeholder="Dentist" value={title} onChange={e => setTitle(e.target.value)} />
        <input className="input date" type="date" aria-label="Date" value={date} onChange={e => setDate(e.target.value)} />
        <input className="input time" type="time" aria-label="One-off starts" value={start} onChange={e => setStart(e.target.value)} />
        <input className="input time" type="time" aria-label="One-off ends" value={end} onChange={e => setEnd(e.target.value)} />
        <button type="button" className="btn" disabled={!title.trim() || minutesOf(end) <= minutesOf(start)} onClick={() => void add()}>Add</button>
      </div>
    </section>
  );
}

/* ── Import a timetable ────────────────────────────────────────────────────── */

const MAX_FILES = 3;
const MAX_BYTES = 10 * 1024 * 1024;

function toBase64(file: File): Promise<string> {
  return new Promise((resolve, reject) => {
    const reader = new FileReader();
    reader.onload = () => resolve(String(reader.result).split(",")[1] ?? "");
    reader.onerror = () => reject(new Error(`${file.name} couldn't be read.`));
    reader.readAsDataURL(file);
  });
}

type EventRow = EventDraft & { key: number; keep: boolean };
type TaskRow = TaskDraft & { key: number; keep: boolean };
let rowKey = 1;

export function Import() {
  const nav = useNav();
  const toast = useToast();
  const prefs = usePrefs();
  const input = useRef<HTMLInputElement>(null);
  const [ai, setAi] = useState<AiIntakeStatus | null>(null);
  const [files, setFiles] = useState<File[]>([]);
  const [over, setOver] = useState(false);
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [events, setEvents] = useState<EventRow[] | null>(null);
  const [tasks, setTasks] = useState<TaskRow[]>([]);
  const [saved, setSaved] = useState(false);

  useEffect(() => { void getAiStatus().then(setAi).catch(() => setAi(null)); }, []);

  function pick(list: FileList | null) {
    if (!list) return;
    const pdfs = [...list].filter(f => f.type === "application/pdf" || f.name.toLowerCase().endsWith(".pdf"));
    const tooBig = pdfs.find(f => f.size > MAX_BYTES);
    if (tooBig) { setError(`${tooBig.name} is over 10 MB. Try exporting just the timetable page.`); return; }
    if (pdfs.length < list.length) setError("Only PDF files can be read here.");
    else setError(null);
    setFiles(f => [...f, ...pdfs].slice(0, MAX_FILES));
  }

  async function read() {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      const attachments: IntakeAttachment[] = await Promise.all(files.map(async f => ({ name: f.name, mediaType: "application/pdf", dataBase64: await toBase64(f) })));
      const result = await readDump(text, attachments);
      setEvents(result.events.map(e => ({ ...e, key: rowKey++, keep: true })));
      setTasks(result.tasks.map(t => ({ ...t, key: rowKey++, keep: !!t.dueDate })));
      setNotice(result.notice ?? null);
      if (result.events.length === 0 && result.tasks.length === 0) setError("Nothing to add was found. Check it's the timetable page, or add classes by hand in Week.");
    } catch (e) {
      setError(problem(e, "The timetable couldn't be read."));
    } finally {
      setBusy(false);
    }
  }

  async function save() {
    if (!events) return;
    setBusy(true);
    try {
      const keep = events.filter(e => e.keep);
      for (const e of keep) await addRecurring({ title: e.title, day: e.day, start: e.start, end: e.end, notes: e.notes ?? null });
      for (const t of tasks.filter(t => t.keep)) await addTask(today(), t.title, t.estimateMinutes, t.dueDate ?? null);
      toast(`Added ${keep.length} weekly event${keep.length === 1 ? "" : "s"}${tasks.some(t => t.keep) ? " and your deadlines" : ""}.`, "ok");
      setSaved(true);
    } catch (e) {
      setError(problem(e, "Some of it couldn't be saved."));
    } finally {
      setBusy(false);
    }
  }

  const edit = (key: number, patch: Partial<EventRow>) => setEvents(es => es && es.map(e => (e.key === key ? { ...e, ...patch } : e)));

  if (saved) return <AfterImport onDone={() => nav.go("plan", "week")} showSuggestion={suggestionVisible(prefs, "class-mode-social")} />;

  return (
    <div className="stack">
      {ai && !ai.configured && (
        <div className="card attention tight row between">
          <span>Reading PDFs needs AI reading turned on. Without it you can still add classes by hand in Week.</span>
          <button type="button" className="btn sm" onClick={() => nav.go("settings", "ai")}>Turn on AI reading</button>
        </div>
      )}

      {events === null ? (
        <>
          <div className="dropzone" data-over={over}
            onDragOver={e => { e.preventDefault(); setOver(true); }} onDragLeave={() => setOver(false)}
            onDrop={e => { e.preventDefault(); setOver(false); pick(e.dataTransfer.files); }}>
            <Icon name="file" size={28} />
            <p className="card-title">Drop your timetable PDF here</p>
            <p className="note">Up to three PDFs, 10 MB each. Classes become weekly events; deadlines become tasks. You review everything first.</p>
            <button type="button" className="btn" onClick={() => input.current?.click()}>Choose a file</button>
            <input ref={input} type="file" accept="application/pdf,.pdf" multiple hidden onChange={e => { pick(e.target.files); e.target.value = ""; }} />
          </div>
          {files.length > 0 && (
            <div className="row">{files.map(f => (
              <span key={f.name} className="pill">{f.name}
                <button type="button" className="btn icon" style={{ minHeight: 18, width: 18 }} aria-label={`Remove ${f.name}`} onClick={() => setFiles(fs => fs.filter(x => x !== f))}><Icon name="close" size={12} /></button>
              </span>))}
            </div>
          )}
          <label className="field">
            <span className="field-label">Anything to add? <span className="muted" style={{ fontWeight: 400 }}>(optional)</span></span>
            <textarea className="input" rows={3} value={text} onChange={e => setText(e.target.value)} placeholder="Only the lectures, not the tutorials. Essay due 14 Nov." />
          </label>
          {error && <p className="error-text" role="alert">{error}</p>}
          <div className="row" style={{ justifyContent: "flex-end" }}>
            <button type="button" className="btn primary lg" disabled={busy || (files.length === 0 && !text.trim())} onClick={() => void read()}>
              {busy ? "Reading… this can take a moment" : "Read timetable"}
            </button>
          </div>
        </>
      ) : (
        <>
          {notice && <div className="card attention tight" role="status">{notice}</div>}
          <section className="card tight" aria-labelledby="found-title">
            <h2 id="found-title" className="card-title">{`Weekly events it found · ${events.length}`}</h2>
            <p className="note" style={{ marginBottom: 8 }}>Untick anything that isn't yours. Fix times here before adding.</p>
            {events.map(e => (
              <div key={e.key} className="row nowrap" style={{ padding: "6px 0", borderBottom: "1px solid var(--line)" }}>
                <input type="checkbox" aria-label={`Add ${e.title}`} checked={e.keep} onChange={x => edit(e.key, { keep: x.target.checked })} />
                <input className="input" aria-label="Title" value={e.title} onChange={x => edit(e.key, { title: x.target.value })} />
                <select className="input" style={{ width: 92 }} aria-label="Day" value={e.day} onChange={x => edit(e.key, { day: x.target.value as Day })}>
                  {DAYS.map(d => <option key={d} value={d}>{DAY_SHORT[d]}</option>)}
                </select>
                <input className="input time" type="time" aria-label="Starts" value={e.start} onChange={x => edit(e.key, { start: x.target.value })} />
                <input className="input time" type="time" aria-label="Ends" value={e.end} onChange={x => edit(e.key, { end: x.target.value })} />
              </div>
            ))}
          </section>
          {tasks.length > 0 && (
            <section className="card tight" aria-labelledby="deadlines-found">
              <h2 id="deadlines-found" className="card-title">Deadlines and tasks</h2>
              {tasks.map(t => (
                <label key={t.key} className="row nowrap" style={{ padding: "6px 0" }}>
                  <input type="checkbox" checked={t.keep} onChange={x => setTasks(ts => ts.map(y => (y.key === t.key ? { ...y, keep: x.target.checked } : y)))} />
                  <span style={{ flex: 1 }}>{t.title}</span>
                  {t.dueDate && <Pill tone="attention">{`Due ${dueLabel(t.dueDate)}`}</Pill>}
                </label>
              ))}
            </section>
          )}
          {error && <p className="error-text" role="alert">{error}</p>}
          <div className="row" style={{ justifyContent: "flex-end" }}>
            <button type="button" className="btn" onClick={() => { setEvents(null); setTasks([]); }}>Start over</button>
            <button type="button" className="btn primary lg" disabled={busy || (!events.some(e => e.keep) && !tasks.some(t => t.keep))} onClick={() => void save()}>
              {busy ? "Adding…" : "Add to my week"}
            </button>
          </div>
        </>
      )}
    </div>
  );
}

/** Right after a timetable lands: the moment class mode makes the most sense. */
function AfterImport({ onDone, showSuggestion }: { onDone: () => void; showSuggestion: boolean }) {
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  const [visible, setVisible] = useState(showSuggestion);

  async function accept() {
    setBusy(true);
    try {
      const [snapshot, recurring] = await Promise.all([getRules(), getRecurring()]);
      const rules = classModeRules(snapshot.rules, recurring);
      if (!rules) { toast("Social media already has rules, so nothing was added.", "attention"); setVisible(false); return; }
      const result = await propose(rules, snapshot.version);
      if (result.status === "applied") {
        toast("Social media is now blocked during your classes.", "focus");
        dismissSuggestion("class-mode-social", "never");
        setVisible(false);
      } else {
        toast("That change wasn't accepted.", "attention");
      }
    } catch (e) {
      toast(problem(e, "That couldn't be applied."), "error");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="stack">
      <div className="card accent">
        <p className="card-title">Your week is in.</p>
        <p className="muted">Plans now fit around your classes. You can change them any time in Week.</p>
      </div>
      {visible && (
        <aside className="suggestion" aria-label="A suggestion">
          <span className="kicker">✦ A suggestion for you</span>
          <p className="text">Block Social media during your classes?</p>
          <p className="why">Blocking more is instant. Undoing it later waits until the next morning, like any loosening.</p>
          <div className="row">
            <button type="button" className="btn primary sm" disabled={busy} onClick={() => void accept()}>Block during classes</button>
            <button type="button" className="btn sm" onClick={() => { dismissSuggestion("class-mode-social", "later"); setVisible(false); }}>Not now</button>
            <button type="button" className="btn quiet sm" onClick={() => { dismissSuggestion("class-mode-social", "never"); setVisible(false); }}>Never</button>
          </div>
        </aside>
      )}
      <div><button type="button" className="btn primary" onClick={onDone}>See my week</button></div>
    </div>
  );
}

/* ── Deadlines ─────────────────────────────────────────────────────────────── */

/**
 * Focus minutes realistically free from now until the end of `due`: the planned
 * day minus fixed events, with a quarter set aside for breaks.
 */
export function freeMinutesUntil(due: string, prefs: Pick<Prefs, "dayStart" | "dayEnd">, recurring: RecurringEvent[], now = new Date()): number {
  let total = 0;
  const end = new Date(`${due}T00:00:00`);
  for (let d = new Date(now.getFullYear(), now.getMonth(), now.getDate()); d <= end; d.setDate(d.getDate() + 1)) {
    const isToday = toApiDate(d) === toApiDate(now);
    const from = Math.max(minutesOf(prefs.dayStart), isToday ? nowMinutes(now) : 0);
    const to = minutesOf(prefs.dayEnd);
    if (to <= from) continue;
    const busy = recurring.filter(r => r.day === weekdayOf(d))
      .reduce((s, r) => s + Math.max(0, Math.min(to, minutesOf(r.end)) - Math.max(from, minutesOf(r.start))), 0);
    total += Math.max(0, to - from - busy);
  }
  return Math.round(total * 0.75);
}

export function Deadlines() {
  const prefs = usePrefs();
  const nav = useNav();
  const toast = useToast();
  const [tasks, setTasks] = useState<Task[] | null>(null);
  const [recurring, setRecurring] = useState<RecurringEvent[]>([]);
  const [title, setTitle] = useState("");
  const [due, setDue] = useState(() => { const d = new Date(); d.setDate(d.getDate() + 3); return toApiDate(d); });
  const [estimate, setEstimate] = useState(120);
  const [error, setError] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const [t, r] = await Promise.all([openTasksAhead(), getRecurring()]);
      setTasks(t);
      setRecurring(r);
    } catch (e) {
      setError(problem(e, "Deadlines couldn't be loaded."));
    }
  }, []);
  useEffect(() => { void load(); }, [load]);

  async function add() {
    if (!title.trim()) return;
    try {
      await addTask(today(), title.trim(), estimate, due);
      setTitle("");
      toast("Deadline added. It's on today's list too.", "ok");
      void load();
    } catch (e) {
      toast(problem(e, "That couldn't be added."), "error");
    }
  }

  const withDue = (tasks ?? []).filter(t => t.dueDate).sort((a, b) => a.dueDate!.localeCompare(b.dueDate!));

  return (
    <div className="stack">
      {error && <p className="error-text" role="alert">{error}</p>}
      <section className="card stack-sm" aria-labelledby="deadline-add">
        <h2 id="deadline-add" className="card-title">Add a deadline</h2>
        <div className="row">
          <input className="input" style={{ flex: "1 1 200px" }} aria-label="What's due" placeholder="Climate policy essay" value={title} onChange={e => setTitle(e.target.value)} />
          <input className="input date" type="date" aria-label="Due date" min={today()} value={due} onChange={e => setDue(e.target.value)} />
          <div className="stepper-num" role="group" aria-label="Work it needs">
            <button type="button" aria-label="30 minutes less" onClick={() => setEstimate(m => Math.max(15, m - 30))}>−</button>
            <span>{duration(estimate)}</span>
            <button type="button" aria-label="30 minutes more" onClick={() => setEstimate(m => Math.min(1440, m + 30))}>+</button>
          </div>
          <button type="button" className="btn primary" disabled={!title.trim()} onClick={() => void add()}>Add</button>
        </div>
      </section>

      {tasks === null ? <p className="muted">Loading…</p> : withDue.length === 0 ? (
        <div className="empty-soft">No deadlines yet. Add one above, or import a syllabus PDF.</div>
      ) : withDue.map(t => {
        const needed = withDue.filter(x => x.dueDate! <= t.dueDate!).reduce((s, x) => s + (x.estimateMinutes ?? 60), 0);
        const free = freeMinutesUntil(t.dueDate!, prefs, recurring);
        const ratio = free > 0 ? needed / free : 2;
        const over = ratio > 1;
        return (
          <article key={t.id} className="card tight stack-sm" aria-label={t.title}>
            <div className="row between">
              <div>
                <p className="card-title" style={{ margin: 0 }}>{t.title}</p>
                <p className="note">{`Due ${dueLabel(t.dueDate!)} · ${duration(t.estimateMinutes ?? 60)} of work`}</p>
              </div>
              <Pill tone={over ? "attention" : "accent"}>{ratio <= 0.6 ? "Fits comfortably" : over ? "Tight" : "Fits if you start soon"}</Pill>
            </div>
            <div className={over ? "capacity over" : "capacity"} role="img" aria-label={`${duration(needed)} needed, about ${duration(free)} free before then`}>
              <i style={{ width: `${Math.min(100, ratio * 100)}%` }} />
            </div>
            <div className="row between">
              <span className="note">{`${duration(needed)} due by then · about ${duration(free)} free before it`}{over ? ". Worth starting a little today, or trimming the scope." : ""}</span>
              <button type="button" className="btn sm" onClick={() => nav.startFocus({ title: t.title, minutes: prefs.focusMinutes, taskId: t.id })}>
                <Icon name="play" size={12} />{`Start ${prefs.focusMinutes} min`}
              </button>
            </div>
          </article>
        );
      })}
    </div>
  );
}
