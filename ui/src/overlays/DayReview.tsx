/**
 * The two-minute end-of-day review: what got done, and where each unfinished task
 * goes. Nothing is scored. Carrying a task forward is the default because most
 * unfinished work is simply unfinished, not abandoned.
 */
import { useEffect, useState } from "react";
import { addTask, getTasks, patchTask, type Task } from "../api";
import { setPrefs } from "../prefs";
import { toApiDate, today } from "../time";
import { Modal, problem, useToast } from "../ui";

type Fate = "tomorrow" | "letgo";

export function DayReview({ onClose }: { onClose: () => void }) {
  const toast = useToast();
  const [tasks, setTasks] = useState<Task[] | null>(null);
  const [fates, setFates] = useState<Record<string, Fate>>({});
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    void getTasks(today()).then(setTasks).catch(e => setError(problem(e, "Today's tasks couldn't be loaded.")));
  }, []);

  const done = tasks?.filter(t => t.status === "completed") ?? [];
  const open = tasks?.filter(t => t.status === "planned") ?? [];

  async function finish() {
    setBusy(true);
    setError(null);
    const tomorrow = new Date();
    tomorrow.setDate(tomorrow.getDate() + 1);
    try {
      for (const t of open) {
        if ((fates[t.id] ?? "tomorrow") === "tomorrow") {
          await addTask(toApiDate(tomorrow), t.title, t.estimateMinutes ?? null, t.dueDate ?? null);
          await patchTask(t.id, { status: "carriedOver" });
        } else {
          await patchTask(t.id, { status: "abandoned" });
        }
      }
      setPrefs({ reviewedOn: today() });
      window.dispatchEvent(new Event("follow-through:tasks-changed"));
      toast(done.length ? `Nice day. ${done.length} done. See you tomorrow.` : "Day closed. Tomorrow is a fresh start.", "ok");
      onClose();
    } catch (e) {
      setError(problem(e, "Some tasks couldn't be moved."));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal label="End-of-day review" onClose={onClose} wide>
      <div>
        <p className="modal-kicker">End-of-day review · about two minutes</p>
        <h2 className="modal-title">{done.length ? "Look what you finished." : "Every day counts, even the quiet ones."}</h2>
      </div>

      {tasks === null && !error && <p className="muted">Loading today…</p>}

      {done.length > 0 && (
        <div className="card accent tight">
          <p className="card-title">{`Done today · ${done.length}`}</p>
          <ul className="steps-list">{done.map(t => <li key={t.id}>{t.title}</li>)}</ul>
        </div>
      )}

      {open.length > 0 && (
        <div className="stack-sm">
          <p className="card-title">Still open. Where should these go?</p>
          {open.map(t => (
            <div key={t.id} className="row between nowrap" style={{ padding: "6px 0", borderBottom: "1px solid var(--line)" }}>
              <span>{t.title}</span>
              <div className="segmented" role="group" aria-label={`Where ${t.title} goes`}>
                <button type="button" aria-pressed={(fates[t.id] ?? "tomorrow") === "tomorrow"} onClick={() => setFates(f => ({ ...f, [t.id]: "tomorrow" }))}>Tomorrow</button>
                <button type="button" aria-pressed={fates[t.id] === "letgo"} onClick={() => setFates(f => ({ ...f, [t.id]: "letgo" }))}>Let it go</button>
              </div>
            </div>
          ))}
          <p className="note">Letting a task go is a decision, not a failure.</p>
        </div>
      )}

      {tasks && tasks.length === 0 && <p className="muted">No tasks today. Resting is part of the plan too.</p>}
      {error && <p className="error-text" role="alert">{error}</p>}

      <div className="modal-actions">
        <button type="button" className="btn" onClick={onClose}>Later</button>
        <button type="button" className="btn primary" disabled={busy || tasks === null} onClick={() => void finish()}>{busy ? "Saving…" : "Close the day"}</button>
      </div>
    </Modal>
  );
}
