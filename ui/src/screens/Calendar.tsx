/**
 * CALENDAR — a local week view.
 *
 * Local in both senses: the events live in this machine's personal database and
 * never leave it, and nothing here is connected to an external calendar. The
 * brief wants somewhere to put the shape of a day, not another inbox.
 *
 * It is also completely inert with respect to the blocker. An event does not
 * create a rule, open a window, or relax one. Rules live on RULES and are the
 * only thing that changes what is enforced, which is why there is no "block
 * during this meeting" control here: it would be a second, quieter way to
 * change enforcement, and there is exactly one of those on purpose.
 */
import { useEffect, useState } from "react";
import { addEvent, deleteEvent, getEvents, getTasks, type CalendarEvent, type Task } from "../api";
import { Chip, Empty, Panel } from "../components";
import { toApiDate } from "../time";

const DAY_NAMES = ["Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun"];

/** The Monday of the week containing the given date. */
function startOfWeek(d: Date): Date {
  const out = new Date(d);
  out.setHours(0, 0, 0, 0);
  out.setDate(out.getDate() - ((out.getDay() + 6) % 7));
  return out;
}

function addDays(d: Date, n: number): Date {
  const out = new Date(d);
  out.setDate(out.getDate() + n);
  return out;
}

function timeOf(iso: string): string {
  const d = new Date(iso);
  const pad = (n: number) => String(n).padStart(2, "0");
  return `${pad(d.getHours())}:${pad(d.getMinutes())}`;
}

/** A local wall-clock date and time as the ISO instant the API stores. */
function toInstant(date: string, time: string): string {
  return new Date(`${date}T${time}`).toISOString();
}

export function Calendar() {
  const [weekStart, setWeekStart] = useState(() => startOfWeek(new Date()));
  const [events, setEvents] = useState<CalendarEvent[] | null>(null);
  const [tasks, setTasks] = useState<Task[]>([]);
  const [error, setError] = useState<string | null>(null);

  const days = Array.from({ length: 7 }, (_, i) => addDays(weekStart, i));
  const from = toApiDate(weekStart);
  const to = toApiDate(addDays(weekStart, 6));

  async function refresh() {
    const [entries, todayTasks] = await Promise.all([getEvents(from, to), getTasks(toApiDate(new Date()))]);
    setEvents(entries);
    setTasks(todayTasks);
  }

  useEffect(() => {
    void refresh();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [from, to]);

  const todayKey = toApiDate(new Date());

  return (
    <div className="stack">
      <Panel
        title={`Week of ${weekStart.toLocaleDateString("en", { day: "2-digit", month: "long" })}`}
        aside={events ? <Chip>{`${events.length} events`}</Chip> : undefined}
      >
        <div className="cluster" style={{ marginBottom: 14 }}>
          <button
            type="button"
            className="btn ghost"
            onClick={() => setWeekStart(addDays(weekStart, -7))}
          >
            Previous
          </button>
          <button
            type="button"
            className="btn ghost"
            onClick={() => setWeekStart(startOfWeek(new Date()))}
          >
            This week
          </button>
          <button
            type="button"
            className="btn ghost"
            onClick={() => setWeekStart(addDays(weekStart, 7))}
          >
            Next
          </button>
        </div>

        {events === null ? (
          <Empty>Loading</Empty>
        ) : (
          <div className="week">
            {days.map((day, i) => {
              const key = toApiDate(day);
              const onDay = events
                .filter((e) => toApiDate(new Date(e.startsAt)) === key)
                .sort((a, b) => a.startsAt.localeCompare(b.startsAt));

              return (
                <div className={key === todayKey ? "week-day today" : "week-day"} key={key}>
                  <header>
                    <span className="label">{DAY_NAMES[i]}</span>
                    <span className="num">{day.getDate()}</span>
                  </header>

                  {onDay.length === 0 ? (
                    <p className="week-none">—</p>
                  ) : (
                    onDay.map((e) => (
                      <button
                        key={e.id}
                        type="button"
                        className="week-event"
                        title="Remove this event"
                        onClick={async () => {
                          await deleteEvent(e.id);
                          await refresh();
                        }}
                      >
                        <b>{e.allDay ? "All day" : timeOf(e.startsAt)}</b>
                        <span>{e.title}</span>
                      </button>
                    ))
                  )}
                </div>
              );
            })}
          </div>
        )}
      </Panel>

      <Panel title="Today — tasks" footnote="Events are shown beside tasks. Calendar events do not change rule windows.">
        {tasks.length === 0 ? <Empty>Nothing planned today</Empty> : tasks.map(task => <div className="task-row" key={task.id}>
          <span className={task.status === "completed" ? "task-title done" : "task-title"}>{task.title}</span>
          <Chip>{task.status === "completed" ? "Done" : "Open"}</Chip>
        </div>)}
      </Panel>
      <NewEvent
        defaultDate={todayKey}
        error={error}
        onError={setError}
        onAdded={() => void refresh()}
      />
    </div>
  );
}

function NewEvent({
  defaultDate,
  error,
  onError,
  onAdded,
}: {
  defaultDate: string;
  error: string | null;
  onError: (message: string | null) => void;
  onAdded: () => void;
}) {
  const [title, setTitle] = useState("");
  const [date, setDate] = useState(defaultDate);
  const [start, setStart] = useState("09:00");
  const [end, setEnd] = useState("10:00");
  const [allDay, setAllDay] = useState(false);
  const [busy, setBusy] = useState(false);

  async function submit() {
    const trimmed = title.trim();
    if (!trimmed) {
      onError("An event needs a title.");
      return;
    }

    // Checked here as well as on the server so the message names the field the
    // person can see, rather than surfacing a validation error from the API.
    if (!allDay && end <= start) {
      onError("The end time has to be after the start time.");
      return;
    }

    setBusy(true);
    onError(null);
    try {
      await addEvent({
        title: trimmed,
        startsAt: allDay ? toInstant(date, "00:00") : toInstant(date, start),
        endsAt: allDay ? toInstant(date, "23:59") : toInstant(date, end),
        allDay,
      });
      setTitle("");
      onAdded();
    } catch (e) {
      onError(e instanceof Error ? e.message : "The event could not be saved.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel title="Add an event" footnote="Local to this machine, and never sent anywhere">
      <div className="cluster" style={{ marginBottom: 10 }}>
        <input
          id="event-title"
          className="input"
          placeholder="What is happening?"
          value={title}
          onChange={(e) => setTitle(e.target.value)}
          onKeyDown={(e) => {
            if (e.key === "Enter") void submit();
          }}
        />
      </div>

      <div className="cluster">
        <input
          id="event-date"
          className="input"
          type="date"
          value={date}
          onChange={(e) => setDate(e.target.value)}
          style={{ maxWidth: 170 }}
        />
        <input
          id="event-start"
          className="input"
          type="time"
          value={start}
          disabled={allDay}
          onChange={(e) => setStart(e.target.value)}
          style={{ maxWidth: 120 }}
        />
        <input
          id="event-end"
          className="input"
          type="time"
          value={end}
          disabled={allDay}
          onChange={(e) => setEnd(e.target.value)}
          style={{ maxWidth: 120 }}
        />
        <label className="cluster" style={{ gap: 6, fontSize: 11.5, color: "var(--text-2)" }}>
          <input
            id="event-all-day"
            type="checkbox"
            checked={allDay}
            onChange={(e) => setAllDay(e.target.checked)}
          />
          All day
        </label>
        <button type="button" className="btn" disabled={busy} onClick={() => void submit()}>
          {busy ? "Saving" : "Add"}
        </button>
      </div>

      {error ? (
        <p className="prose" style={{ margin: "10px 0 0", color: "var(--alert)" }}>
          {error}
        </p>
      ) : null}

      <p className="prose" style={{ margin: "10px 0 0", color: "var(--text-4)" }}>
        Click an event in the week above to remove it.
      </p>
    </Panel>
  );
}
