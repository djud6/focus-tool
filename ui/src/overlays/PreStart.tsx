/**
 * Before a focus block starts: how long, and exactly what gets blocked until when.
 *
 * The end time is the one promise this dialog makes, so it is said twice: once as
 * the headline and once for the case people worry about, stopping early. Stopping
 * ends the timer; the focus list stays blocked until the planned end.
 */
import { useState } from "react";
import { startSession } from "../api";
import { describeList } from "../packs";
import { rememberTinyStep, useNav, useService, type StartRequest } from "../service";
import { Icon, Modal, hhmm, problem, useToast } from "../ui";

const LENGTHS = [5, 10, 25, 50];

export function PreStart({ request, onClose }: { request: StartRequest; onClose: () => void }) {
  const { status, focus, offline, running, refresh } = useService();
  const { go } = useNav();
  const toast = useToast();
  const [minutes, setMinutes] = useState(request.minutes);
  const [step, setStep] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const options = [...new Set([...LENGTHS, request.minutes])].sort((a, b) => a - b);
  const ends = new Date(Date.now() + minutes * 60_000);
  // A block already holding the list keeps holding it to its own end, if that is later.
  const held = focus?.activeUntilUtc ? new Date(focus.activeUntilUtc) : null;
  const until = held && held > ends ? held : ends;
  const blocking = status?.enforcementActive ?? false;
  const list = focus?.patterns ?? [];
  const what = describeList(list);

  async function start() {
    setBusy(true);
    setError(null);
    try {
      const session = await startSession(minutes, "work", request.taskId ?? undefined);
      if (step.trim()) rememberTinyStep(session.id, step.trim());
      await refresh();
      toast(blocking && list.length ? `Focus started. ${what} blocked until ${hhmm(until)}.` : "Focus started. One thing at a time.", "focus");
      onClose();
    } catch (e) {
      setError(problem(e, "The focus block could not start."));
    } finally {
      setBusy(false);
    }
  }

  return (
    <Modal label="Start a focus block" onClose={onClose}>
      <div>
        <p className="modal-kicker">{request.fixedMinutes ? "Next in your plan" : "Just start · a real focus block"}</p>
        <h2 className="modal-title">{request.title}</h2>
      </div>

      <div className="row" role="group" aria-label="Length">
        {options.map(m => (
          <button key={m} type="button" className="chip" aria-pressed={minutes === m} onClick={() => setMinutes(m)}>{`${m} min`}</button>
        ))}
      </div>

      {offline ? (
        <div className="disclosure off"><b>The helper isn't answering</b>A focus block can't start until it's back.</div>
      ) : !blocking ? (
        <div className="disclosure off">
          <b>{`Ends at ${hhmm(ends)}. Nothing gets blocked.`}</b>
          Blocking is switched off, so this is a plain timer. <button type="button" className="link-btn" onClick={() => go("focus")}>Turn blocking on</button>
        </div>
      ) : list.length === 0 ? (
        <div className="disclosure off">
          <b>{`Ends at ${hhmm(ends)}. Nothing gets blocked.`}</b>
          Your focus list is empty. <button type="button" className="link-btn" onClick={() => go("focus")}>Choose what to block</button>
        </div>
      ) : (
        <div className="disclosure">
          <b>{`Blocks ${what} until ${hhmm(until)}`}</b>
          {`If you stop early, the timer stops but these stay blocked until ${hhmm(until)}.`}
        </div>
      )}

      <label className="field">
        <span className="field-label">First tiny step <span className="muted" style={{ fontWeight: 400 }}>(optional)</span></span>
        <input className="input" placeholder="Just open it and look at it" value={step} onChange={e => setStep(e.target.value)}
          onKeyDown={e => { if (e.key === "Enter" && !busy) void start(); }} />
      </label>

      {running && <p className="note">{`A ${running.phase === "work" ? "focus block" : "break"} is already running. Stop it first, from Today or the mini timer.`}</p>}
      {error && <p className="error-text" role="alert">{error}</p>}

      <div className="modal-actions">
        <button type="button" className="btn" onClick={onClose}>Not yet</button>
        <button type="button" className="btn focus" disabled={busy || !!offline || !!running} onClick={() => void start()}>
          <Icon name="play" size={14} />{busy ? "Starting…" : "Start focus"}
        </button>
      </div>
    </Modal>
  );
}
