/**
 * The focus list: what a work session blocks until its planned end.
 *
 * Adding and removing are both instant, because neither touches a block that is
 * already running; the list a block started with is the list it keeps.
 */
import { useEffect, useState } from "react";
import { getFocus, setFocusList, ServiceError, type Focus } from "../api";
import { Chip, Empty, Panel } from "../components";
import { clockOnly } from "../time";

export function FocusList({ blockingOn }: { blockingOn: boolean | null }) {
  const [focus, setFocus] = useState<Focus | null>(null);
  const [draft, setDraft] = useState("");
  const [problem, setProblem] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    const load = () => void getFocus().then(f => { if (!cancelled) setFocus(f); }).catch(() => undefined);
    load();
    const timer = setInterval(load, 5000);
    return () => { cancelled = true; clearInterval(timer); };
  }, []);

  async function save(patterns: string[]) {
    setProblem(null);
    try {
      setFocus(await setFocusList(patterns));
    } catch (e) {
      setProblem(e instanceof ServiceError ? e.message : "The list could not be saved.");
    }
  }

  function add() {
    const entry = draft.trim().toLowerCase().replace(/^https?:\/\//, "").replace(/^www\./, "").replace(/\/$/, "");
    if (!entry || !focus) return;
    setDraft("");
    if (!focus.patterns.includes(entry)) void save([...focus.patterns, entry]);
  }

  const active = focus?.activeUntilUtc ? focus : null;

  return (
    <Panel
      title="Focus list"
      aside={active ? <Chip tone="stop">{`Blocked until ${clockOnly(active.activeUntilUtc!)}`}</Chip> : <Chip>{`${focus?.patterns.length ?? 0}`}</Chip>}
      footnote="Starting a work session blocks these until it ends, even if you stop early"
    >
      {blockingOn === false && (
        <p className="prose" style={{ margin: "0 0 12px", color: "var(--amber)" }}>
          Blocking is switched off, so a work session will not block anything. Turn it on at the top.
        </p>
      )}
      {focus === null ? <Empty>Loading</Empty> : focus.patterns.length === 0 ? (
        <Empty>Nothing yet. Add the sites and apps that pull you away.</Empty>
      ) : (
        <div className="cluster">
          {focus.patterns.map(p => (
            <button key={p} type="button" className="btn ghost" title="Remove from the focus list"
              onClick={() => void save(focus.patterns.filter(x => x !== p))}>
              {p} ×
            </button>
          ))}
        </div>
      )}
      <div className="cluster" style={{ marginTop: 12, flexWrap: "nowrap" }}>
        <input aria-label="Add to focus list" className="input" placeholder="youtube.com  ·  steam.exe"
          value={draft} onChange={e => setDraft(e.target.value)} onKeyDown={e => { if (e.key === "Enter") add(); }} />
        <button type="button" className="btn" onClick={add} disabled={!draft.trim()}>Add</button>
      </div>
      {problem && <p className="prose" style={{ margin: "8px 0 0", color: "var(--alert)" }}>{problem}</p>}
      {active && active.activePatterns.length > 0 && (
        <p className="prose" style={{ margin: "8px 0 0", color: "var(--text-3)" }}>
          {`Blocked now: ${active.activePatterns.join(", ")}`}
        </p>
      )}
    </Panel>
  );
}
