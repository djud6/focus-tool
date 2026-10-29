/**
 * Quick capture: get a thought out of your head without leaving what you are doing.
 * One line, Enter, gone. It lands in today's tasks (or tomorrow's, with /tomorrow),
 * and Undo is right there in case it was a typo.
 */
import { useState } from "react";
import { addTask, deleteTask } from "../api";
import { parseCapture } from "../quick";
import { Modal, duration, problem, useToast } from "../ui";

export function Capture({ onClose }: { onClose: () => void }) {
  const toast = useToast();
  const [text, setText] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const parsed = parseCapture(text);

  async function save() {
    if (!parsed) return;
    setBusy(true);
    setError(null);
    try {
      const task = await addTask(parsed.date, parsed.title, parsed.minutes);
      window.dispatchEvent(new Event("follow-through:tasks-changed"));
      toast(parsed.tomorrow ? "Captured for tomorrow." : "Captured. It's in today's tasks.", "ok", {
        label: "Undo",
        run: () => void deleteTask(task.id).then(() => window.dispatchEvent(new Event("follow-through:tasks-changed"))),
      });
      onClose();
    } catch (e) {
      setError(problem(e, "That couldn't be saved."));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal label="Capture a thought" onClose={onClose}>
      <div>
        <p className="modal-kicker">Capture a thought</p>
        <h2 className="modal-title">What's on your mind?</h2>
      </div>
      <input className="input" autoFocus aria-label="Thought" placeholder="Email prof Lee about the lab 10m"
        value={text} onChange={e => setText(e.target.value)} onKeyDown={e => { if (e.key === "Enter" && !busy) void save(); }}
        style={{ fontSize: 15, minHeight: 46 }} />
      <p className="note">
        {parsed
          ? `Adds “${parsed.title}” to ${parsed.tomorrow ? "tomorrow" : "today"}${parsed.minutes ? `, about ${duration(parsed.minutes)}` : ""}.`
          : <>Add a time like <code>25m</code> or <code>1h30</code>, or <code>/tomorrow</code> for anything that can wait.</>}
      </p>
      {error && <p className="error-text" role="alert">{error}</p>}
      <div className="modal-actions">
        <button type="button" className="btn" onClick={onClose}>Cancel</button>
        <button type="button" className="btn primary" disabled={!parsed || busy} onClick={() => void save()}>{busy ? "Saving…" : "Capture"}</button>
      </div>
    </Modal>
  );
}
