import { useEffect, useState } from "react";
import { getBreaks, getPlannedBreaks, requestBreak, cancelBreak, planBreak, cancelPlannedBreak, saveBreakSettings, type BreakStatus, type PlannedBreak } from "../api";
import { Panel, Row, Chip } from "../components";

const localTime = (value: string) => new Date(value).toLocaleString();
const clock = (seconds: number) => `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, "0")}`;

export function Breaks() {
  const [status, setStatus] = useState<BreakStatus | null>(null);
  const [planned, setPlanned] = useState<PlannedBreak[]>([]);
  const [error, setError] = useState("");
  const [busy, setBusy] = useState(false);
  const [reason, setReason] = useState("");
  const [minutes, setMinutes] = useState("");
  const [start, setStart] = useState("");
  const [end, setEnd] = useState("");
  const [note, setNote] = useState("");
  const [length, setLength] = useState("");
  const [waits, setWaits] = useState("");
  const [message, setMessage] = useState("");
  const [sampledAt, setSampledAt] = useState(0);
  const [now, setNow] = useState(() => Date.now());

  async function refresh() {
    const [s, p] = await Promise.all([getBreaks(), getPlannedBreaks()]);
    setStatus(s); setPlanned(p); setSampledAt(Date.now());
  }
  useEffect(() => {
    let disposed = false;
    async function poll() {
      try {
        const [s, p] = await Promise.all([getBreaks(), getPlannedBreaks()]);
        if (!disposed) { setStatus(s); setPlanned(p); setSampledAt(Date.now()); setError(""); }
      } catch (e) { if (!disposed) setError(e instanceof Error ? e.message : "Breaks could not be loaded."); }
    }
    void poll();
    const timer = setInterval(() => void poll(), 5000);
    const tick = setInterval(() => setNow(Date.now()), 1000);
    return () => { disposed = true; clearInterval(timer); clearInterval(tick); };
  }, []);
  async function act(action: () => Promise<unknown>) {
    setBusy(true); setError(""); setMessage("");
    try { await action(); await refresh(); }
    catch (e) { setError(e instanceof Error ? e.message : "The request could not be completed."); }
    finally { setBusy(false); }
  }
  const seconds = status?.state === "waiting" ? status.waitRemainingSeconds : status?.remainingSeconds;
  const remaining = seconds == null ? null : Math.max(0, seconds - Math.floor((now - sampledAt) / 1000));

  return <div className="screen-split breaks-screen">
    <div className="stack">
      <Panel title="Take a break" aside={status ? <Chip>{status.state}</Chip> : undefined} footnote="Time away from the screen counts too. Permanent rules stay in place.">
        {error && <p role="alert">{error}</p>}
        {!status ? <p>Breaks are unavailable until the service provides them.</p> : status.state === "idle" ? <>
          <Row k="Breaks in the last seven days">{status.takenInLastSevenDays}</Row>
          <Row k="Wait before starting">{status.nextWaitMinutes === null ? (status.nextWaitUntilLocal ? localTime(status.nextWaitUntilLocal) : "Next morning") : `${status.nextWaitMinutes} minutes`}</Row>
          <form onSubmit={e => { e.preventDefault(); void act(async () => { await requestBreak({ reason: reason.trim(), minutes: minutes ? Number(minutes) : null }); setReason(""); }); }}>
            <label>Reason<input required maxLength={500} value={reason} onChange={e => setReason(e.target.value)} /></label>
            <label>Minutes<input type="number" min="1" max={status.settings.lengthMinutes} placeholder={String(status.settings.lengthMinutes)} value={minutes} onChange={e => setMinutes(e.target.value)} /></label>
            <button disabled={busy || !reason.trim()}>Take a break</button>
          </form>
        </> : <>
          <p>{status.reason}</p>
          <Row k={status.state === "waiting" ? "Starts in" : "Time remaining"}>{remaining === null ? "Checking" : clock(remaining)}</Row>
          {status.state === "active" && remaining !== null && <>
            <Row k="Ends at">{new Date(sampledAt + (status.remainingSeconds ?? 0) * 1000).toLocaleTimeString()}</Row>
            {remaining <= 300 && <p role="status">Five minutes or less remain. Rules return when the break ends.</p>}
          </>}
          {remaining === 0 && <p>Checking the service for the current state.</p>}
          <button disabled={busy} onClick={() => void act(cancelBreak)}>{status.state === "waiting" ? "Cancel wait" : "End break early"}</button>
        </>}
      </Panel>
      <Panel title="Planned breaks">
        {planned.map(p => <div key={p.id} className="row"><span>{localTime(p.startLocal)} – {localTime(p.endLocal)}{p.note ? ` · ${p.note}` : ""}</span><button disabled={busy} onClick={() => void act(() => cancelPlannedBreak(p.id))}>{p.running ? "End" : "Cancel"}</button></div>)}
        {status && <form onSubmit={e => { e.preventDefault(); void act(async () => { if (new Date(end) <= new Date(start) || new Date(end).getTime() - new Date(start).getTime() > 86400000) throw new Error("Choose an end after the start, within 24 hours."); await planBreak({ startLocal: start, endLocal: end, note: note.trim() || null }); setStart(""); setEnd(""); setNote(""); }); }}>
          <p>Available from {localTime(status.earliestPlannedStartLocal)}. Planned breaks do not count toward the wait table.</p>
          <label>Start<input required type="datetime-local" min={status.earliestPlannedStartLocal.slice(0, 16)} value={start} onChange={e => setStart(e.target.value)} /></label>
          <label>End<input required type="datetime-local" min={start} value={end} onChange={e => setEnd(e.target.value)} /></label>
          <label>Note<input maxLength={500} value={note} onChange={e => setNote(e.target.value)} /></label>
          <button disabled={busy}>Book break</button>
        </form>}
      </Panel>
    </div>
    <Panel title="Break settings" footnote="Shorter breaks and steeper waits apply immediately. Loosening waits until the next morning.">
      {status && <>
        <Row k="Current length">{status.settings.lengthMinutes} minutes</Row>
        <Row k="Waits by break count">{status.settings.waitMinutes.map(w => w === null ? "tomorrow" : String(w)).join(", ")}</Row>
        {status.pendingSettings && <p>Pending: {status.pendingSettings.lengthMinutes} minutes; waits {status.pendingSettings.waitMinutes.map(w => w === null ? "tomorrow" : String(w)).join(", ")}. Applies {status.pendingSettingsEffectiveAtLocal ? localTime(status.pendingSettingsEffectiveAtLocal) : "next morning"}.</p>}
        <form onSubmit={e => { e.preventDefault(); void act(async () => {
          const table = waits ? waits.split(",").map(w => w.trim().toLowerCase() === "tomorrow" ? null : Number(w.trim())) : status.settings.waitMinutes;
          if (table.some(w => w !== null && (!Number.isInteger(w) || w < 0)) || (waits && waits.split(",").some(w => !w.trim()))) throw new Error("Use nonnegative whole minutes or tomorrow, separated by commas.");
          const result = await saveBreakSettings({ lengthMinutes: length ? Number(length) : status.settings.lengthMinutes, waitMinutes: table });
          setMessage(result.outcome === "applied" ? "Settings applied." : `Settings pending until ${result.effectiveAtLocal ? localTime(result.effectiveAtLocal) : "next morning"}.`);
        }); }}>
          <label>Length in minutes<input type="number" min="5" max="240" required value={length || String(status.settings.lengthMinutes)} onChange={e => setLength(e.target.value)} /></label>
          <label>Wait table<input placeholder={status.settings.waitMinutes.map(w => w === null ? "tomorrow" : String(w)).join(", ")} value={waits} onChange={e => setWaits(e.target.value)} /></label>
          <p>Entries start at zero previous breaks. The final entry covers all higher counts. Use “tomorrow” for the next morning.</p>
          <button disabled={busy}>Save settings</button>
        </form>
      </>}
      {message && <p role="status">{message}</p>}
    </Panel>
  </div>;
}
