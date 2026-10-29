/**
 * FOCUS: what gets blocked, when, and what is waiting to change.
 *
 * Plain language throughout. "Stricter changes start right away; changes that make
 * blocking looser take effect tomorrow at 06:00" is the whole asymmetry, and it is
 * shown wherever a change is made, before the button is pressed (spec decision 4).
 * The service decides what counts as looser; this screen only asks it.
 */
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import {
  abandonRequest, cancelBreak, cancelPlannedBreak, classify, getBreaks, getPlannedBreaks, getRules, getUnlockRequests,
  planBreak, propose, requestBreak, setBlocking, setFocusList,
  type BreakStatus, type ChangeClassification, type PlannedBreak, type Rule, type RuleSetSnapshot, type UnlockRequest,
} from "../api";
import { PACKS, entriesOf, packState, withPackAlways, withPackOnList, withoutPackAlways, type Pack, type PackState } from "../packs";
import { DAYS, DAY_SHORT, blockedRangesFrom, describeSchedule, formatTime, parseTime, windowsForBlocked, type Day } from "../schedule";
import { useNav, useService, useTick } from "../service";
import { Icon, Modal, Pill, Tabs, Toggle, countdown, hhmm, problem, useToast, whenLocal } from "../ui";

type FocusTab = "overview" | "breaks" | "changes" | "browsers" | "rule";

export function Focus() {
  const nav = useNav();
  const [rules, setRules] = useState<RuleSetSnapshot | null>(null);
  const [requests, setRequests] = useState<UnlockRequest[]>([]);
  const [error, setError] = useState<string | null>(null);

  const raw = nav.tab ?? "overview";
  const tab: FocusTab = raw.startsWith("rule:") ? "rule" : (["overview", "breaks", "changes", "browsers"].includes(raw) ? raw as FocusTab : "overview");

  const load = useCallback(async () => {
    try {
      const [r, q] = await Promise.all([getRules(), getUnlockRequests()]);
      setRules(r);
      setRequests(q);
      setError(null);
    } catch (e) {
      setError(problem(e, "Your blocking settings couldn't be loaded."));
    }
  }, []);

  useEffect(() => {
    void load();
    const t = setInterval(() => void load(), 15_000);
    return () => clearInterval(t);
  }, [load]);

  return (
    <div className="page">
      <header className="page-head">
        <div>
          <h1 className="page-title">Focus</h1>
          <p className="page-sub">Protect your attention. Stricter changes start right away; looser ones wait until morning.</p>
        </div>
        <MasterSwitch />
      </header>

      {tab !== "rule" && (
        <Tabs label="Focus" value={tab} onChange={t => nav.go("focus", t)} tabs={[
          { id: "overview", label: "Overview" },
          { id: "breaks", label: "Breaks" },
          { id: "changes", label: "Pending changes", count: requests.length },
          { id: "browsers", label: "Browsers" },
        ]} />
      )}

      {error && <p className="error-text" role="alert">{error}</p>}

      {tab === "overview" ? <Overview rules={rules} onChanged={() => void load()} />
        : tab === "rule" ? (rules ? <RuleEditor key={raw} snapshot={rules} draft={raw.slice(5)} onDone={() => { void load(); nav.go("focus"); }} /> : <p className="muted">Loading…</p>)
        : tab === "breaks" ? <Breaks />
        : tab === "changes" ? <Changes requests={requests} onChanged={() => void load()} />
        : <Browsers />}
    </div>
  );
}

/* ── The master switch ─────────────────────────────────────────────────────── */

function MasterSwitch() {
  const { status, refresh } = useService();
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  if (!status) return null;

  const on = status.enforcementActive;
  if (!status.enforcementSwitchable) {
    return <div className={on ? "master" : "master off"}><span className="dot on" /><span className="master-title">{on ? "Blocking is on" : "Blocking is off"}</span></div>;
  }

  async function flip(next: boolean) {
    setBusy(true);
    try {
      await setBlocking(next);
      await refresh();
      toast(next ? "Blocking is on." : "Blocking is off. Your rules are kept for when you turn it back on.", next ? "focus" : "attention");
    } catch (e) {
      toast(problem(e, "Blocking couldn't be switched."), "error");
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className={on ? "master" : "master off"}>
      <div>
        <p className="master-title">{on ? "Blocking is on" : "Blocking is off"}</p>
        <p className="small muted">The adult-content line always stays on.</p>
      </div>
      <Toggle tone="focus" checked={on} disabled={busy} label="Blocking" onChange={next => void flip(next)} />
    </div>
  );
}

/* ── Overview: packs, the focus list, rules ────────────────────────────────── */

function Overview({ rules, onChanged }: { rules: RuleSetSnapshot | null; onChanged: () => void }) {
  const { focus, refresh } = useService();
  const nav = useNav();
  const toast = useToast();
  const [choosing, setChoosing] = useState<{ pack: Pack; state: PackState } | null>(null);
  const [draft, setDraft] = useState("");

  const packSet = new Set(PACKS.flatMap(entriesOf));
  const extras = (focus?.patterns ?? []).filter(p => !packSet.has(p));
  const userRules = (rules?.rules ?? []).filter(r => r.tier !== "permanent");

  async function saveList(patterns: string[], message: string) {
    try {
      await setFocusList(patterns);
      await refresh();
      toast(message, "focus");
    } catch (e) {
      toast(problem(e, "The focus list couldn't be saved."), "error");
    }
  }

  function addExtra() {
    const entry = draft.trim().toLowerCase().replace(/^https?:\/\//, "").replace(/^www\./, "").replace(/\/$/, "");
    if (!entry || !focus) return;
    setDraft("");
    if (!focus.patterns.includes(entry)) void saveList([...focus.patterns, entry], `${entry} is on your focus list.`);
  }

  return (
    <div className="stack" style={{ gap: 28 }}>
      <section aria-labelledby="packs-title">
        <div className="section-head">
          <h2 id="packs-title" className="section-title">Block packs</h2>
          <span className="note">Tap a pack to choose when it's blocked.</span>
        </div>
        <div className="packs">
          {PACKS.map(p => {
            const state = packState(p, focus, rules?.rules ?? null);
            return (
              <button key={p.id} type="button" className="pack" data-on={state !== "off"} onClick={() => setChoosing({ pack: p, state })}
                aria-label={`${p.name}: ${state === "off" ? "off" : state === "focus" ? "blocked during focus blocks" : "always blocked"}`}>
                <span className="pack-head">{p.name}<span className="tick" aria-hidden="true">{state !== "off" && <Icon name="check" size={12} />}</span></span>
                <span className="pack-desc">{p.description}</span>
                <span className="pack-state">{state === "off" ? "Off · tap to block" : state === "focus" ? "During focus blocks" : "Always"}</span>
              </button>
            );
          })}
          <div className="pack builtin" aria-label="Adult content: always blocked">
            <span className="pack-head">Adult content <Pill>Built in</Pill></span>
            <span className="pack-desc">Always blocked, to keep things safe. This one has no off switch.</span>
          </div>
        </div>
      </section>

      <section aria-labelledby="list-title" className="card">
        <div className="section-head" style={{ marginBottom: 6 }}>
          <h2 id="list-title" className="card-title">Also during focus blocks</h2>
          {focus?.activeUntilUtc && <Pill tone="focus">{`Held until ${hhmm(new Date(focus.activeUntilUtc))}`}</Pill>}
        </div>
        <p className="note" style={{ marginBottom: 10 }}>Any other site or app a focus block should block. Changes apply from your next block.</p>
        <div className="row">
          {extras.length === 0 && <span className="muted small">Nothing extra.</span>}
          {extras.map(p => (
            <span key={p} className="pill">{p}
              <button type="button" className="btn icon" style={{ minHeight: 18, width: 18 }} aria-label={`Remove ${p} from the focus list`}
                onClick={() => void saveList(focus!.patterns.filter(x => x !== p), `${p} is off your focus list.`)}><Icon name="close" size={12} /></button>
            </span>
          ))}
        </div>
        <div className="row nowrap" style={{ marginTop: 12 }}>
          <input className="input" aria-label="Add to the focus list" placeholder="discord.com · steam.exe" value={draft}
            onChange={e => setDraft(e.target.value)} onKeyDown={e => { if (e.key === "Enter") addExtra(); }} />
          <button type="button" className="btn" disabled={!draft.trim()} onClick={addExtra}>Add</button>
        </div>
      </section>

      <section aria-labelledby="rules-title" className="card">
        <div className="section-head">
          <h2 id="rules-title" className="card-title">Rules</h2>
          <button type="button" className="btn sm" onClick={() => nav.go("focus", "rule:{}")}><Icon name="plus" size={12} />Add a rule</button>
        </div>
        {rules === null ? <p className="muted">Loading…</p> : userRules.length === 0 ? (
          <p className="muted">No rules yet. Try Ctrl+K and “block twitch 9-5”.</p>
        ) : userRules.map(r => (
          <div key={r.id} className="rule-row">
            <span className="rule-pattern">{r.pattern}</span>
            <span className="muted">{r.tier === "scheduled" ? `${describeSchedule(r.windows)}${r.tameYouTube ? " · YouTube tamed" : ""}` : "Always blocked"}</span>
            <button type="button" className="btn sm" onClick={() => nav.go("focus", `rule:${JSON.stringify({ pattern: r.pattern })}`)}>Edit</button>
          </div>
        ))}
      </section>

      {choosing && rules && (
        <PackDialog pack={choosing.pack} state={choosing.state} rules={rules} onClose={() => setChoosing(null)}
          onChanged={() => { setChoosing(null); onChanged(); void refresh(); }} />
      )}
    </div>
  );
}

function PackDialog({ pack, state, rules, onClose, onChanged }: {
  pack: Pack; state: PackState; rules: RuleSetSnapshot; onClose: () => void; onChanged: () => void;
}) {
  const { focus } = useService();
  const toast = useToast();
  const [choice, setChoice] = useState<PackState>(state === "off" ? "focus" : state);
  const [busy, setBusy] = useState(false);

  async function apply() {
    if (!focus) return;
    setBusy(true);
    try {
      // Off the focus list when it leaves "during focus blocks"; onto it when it arrives.
      if ((state === "focus") !== (choice === "focus")) await setFocusList(withPackOnList(focus, pack, choice === "focus"));

      if (choice === "always" && state !== "always") {
        const result = await propose(withPackAlways(rules.rules, pack), rules.version);
        if (result.status === "conflict") throw new Error("Your rules changed a moment ago. Try again.");
        toast(`${pack.name} is now always blocked.`, "focus");
      } else if (state === "always" && choice !== "always") {
        const result = await propose(withoutPackAlways(rules.rules, pack), rules.version);
        if (result.status === "pending") toast(`${pack.name} stays blocked until ${whenLocal(result.request.effectiveAtLocal)}. You can cancel that in Pending changes.`, "attention");
        else if (result.status === "conflict") throw new Error("Your rules changed a moment ago. Try again.");
        else toast(`${pack.name} updated.`, "ok");
      } else {
        toast(choice === "focus" ? `${pack.name} will be blocked during focus blocks.` : `${pack.name} is off.`, "ok");
      }
      onChanged();
    } catch (e) {
      toast(problem(e, `${pack.name} couldn't be changed.`), "error");
    } finally {
      setBusy(false);
    }
  }

  const looser = state === "always" && choice !== "always";

  return (
    <Modal label={pack.name} onClose={onClose}>
      <div>
        <p className="modal-kicker">Block pack</p>
        <h2 className="modal-title">{pack.name}</h2>
        <p className="muted small" style={{ marginTop: 4 }}>{entriesOf(pack).join(", ")}</p>
      </div>
      <div className="stack-sm" role="radiogroup" aria-label="When it's blocked">
        {([
          ["focus", "During focus blocks", "Blocked only while a focus block runs, until its planned end."],
          ["always", "Always", "Blocked all day, every day. Turning this off later waits until the next morning."],
          ["off", "Off", "Not blocked by this pack."],
        ] as [PackState, string, string][]).map(([id, label, desc]) => (
          <button key={id} type="button" role="radio" aria-checked={choice === id} className="chip" style={{ justifyContent: "flex-start", textAlign: "left", padding: 12 }}
            aria-pressed={choice === id} onClick={() => setChoice(id)}>
            <span><b>{label}</b><br /><span className="small muted">{desc}</span></span>
          </button>
        ))}
      </div>
      {looser && <div className="plain-language loosening"><h3>This makes blocking looser</h3><p>{`${pack.name} stays blocked until tomorrow at 06:00. You can cancel the change before then.`}</p></div>}
      <div className="modal-actions">
        <button type="button" className="btn" onClick={onClose}>Cancel</button>
        <button type="button" className={looser ? "btn" : "btn primary"} disabled={busy || choice === state} onClick={() => void apply()}>
          {busy ? "Saving…" : looser ? "Request for tomorrow" : "Save"}
        </button>
      </div>
    </Modal>
  );
}

/* ── Rule editor ───────────────────────────────────────────────────────────── */

type TypedRange = { from: string; to: string };
const WEEKDAYS: Day[] = ["monday", "tuesday", "wednesday", "thursday", "friday"];

/**
 * One rule, in plain language. Saving replaces any rule for the same site, so this
 * also changes a schedule; the service says whether that is stricter (instant) or
 * looser (tomorrow at 06:00), and the panel beside the form says it first.
 */
export function RuleEditor({ snapshot, draft, onDone }: { snapshot: RuleSetSnapshot; draft: string; onDone: () => void }) {
  const toast = useToast();
  const seed = useMemo(() => { try { return JSON.parse(draft || "{}") as { pattern?: string; from?: string | null; to?: string | null }; } catch { return {}; } }, [draft]);
  const initial = snapshot.rules.find(r => r.pattern === seed.pattern) ?? null;
  const initialBlocked = initial?.tier === "scheduled" ? blockedRangesFrom(initial.windows) : null;

  const [pattern, setPattern] = useState(seed.pattern ?? "");
  const [tier, setTier] = useState<"scheduled" | "blocked">(initial ? (initial.tier === "scheduled" ? "scheduled" : "blocked") : "scheduled");
  const [days, setDays] = useState<Day[]>(initialBlocked?.days ?? (seed.from ? [...DAYS] : WEEKDAYS));
  const [ranges, setRanges] = useState<TypedRange[]>(
    initialBlocked?.ranges.map(r => ({ from: formatTime(r.start), to: formatTime(r.end) }))
      ?? [{ from: seed.from ?? "09:00", to: seed.to ?? "17:00" }]);
  const [edited, setEdited] = useState(!!seed.from);
  const [tame, setTame] = useState(initial?.tameYouTube ?? false);
  const [preview, setPreview] = useState<ChangeClassification | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const debounce = useRef<number | undefined>(undefined);

  const target = pattern.trim().toLowerCase().replace(/^https?:\/\//, "").replace(/^www\./, "").replace(/\/$/, "");
  const existing = snapshot.rules.find(r => r.pattern.toLowerCase() === target) ?? null;
  const isApp = target.endsWith(".exe");
  const permanent = existing?.tier === "permanent";

  const scheduleProblem = tier !== "scheduled" ? null
    : days.length === 0 ? "Pick at least one day."
    : ranges.length === 0 ? "Add a time range."
    : ranges.some(r => parseTime(r.from) === null || parseTime(r.to) === null) ? "Enter both times in every range." : null;

  const windows = useMemo(() => {
    if (tier !== "scheduled" || scheduleProblem) return [];
    // An existing schedule the editor can't show as ranges is kept as-is until edited.
    if (existing?.tier === "scheduled" && !edited) return existing.windows;
    return windowsForBlocked(days, ranges.map(r => ({ start: parseTime(r.from)!, end: parseTime(r.to)! })));
  }, [tier, scheduleProblem, existing, edited, days, ranges]);

  const proposed = useMemo<Rule[] | null>(() => {
    if (!target || scheduleProblem || permanent) return null;
    const rule: Rule = {
      id: existing?.id ?? `ui-${target}`,
      kind: isApp ? "application" : "website",
      pattern: target,
      tier,
      windows,
      safeSearch: existing?.safeSearch ?? false,
      tameYouTube: tier === "scheduled" && !isApp && tame,
      budgetMinutes: existing?.budgetMinutes ?? null,
      createdAtUtc: existing?.createdAtUtc ?? new Date().toISOString(),
    };
    return existing ? snapshot.rules.map(r => (r.id === existing.id ? rule : r)) : [...snapshot.rules, rule];
  }, [target, scheduleProblem, permanent, existing, isApp, tier, windows, tame, snapshot]);

  // Asks the service what the change would mean, as you type. Records nothing.
  useEffect(() => {
    window.clearTimeout(debounce.current);
    setPreview(null);
    if (!proposed) return;
    let cancelled = false;
    debounce.current = window.setTimeout(() => {
      void classify(proposed, snapshot.version).then(v => { if (!cancelled) setPreview(v); }).catch(() => undefined);
    }, 250);
    return () => { cancelled = true; window.clearTimeout(debounce.current); };
  }, [proposed, snapshot.version]);

  async function submit(rulesToPropose: Rule[] | null, removing = false) {
    if (!rulesToPropose) return;
    setBusy(true);
    setError(null);
    try {
      const result = await propose(rulesToPropose, snapshot.version);
      if (result.status === "conflict") setError("Your rules changed a moment ago. Reopen this rule and try again.");
      else if (result.status === "rejected") setError(result.classification.reasons.map(r => r.description).join(" ") || "That change isn't possible.");
      else if (result.status === "pending") { toast(`Saved. It applies ${whenLocal(result.request.effectiveAtLocal)}; cancel any time before then in Pending changes.`, "attention"); onDone(); }
      else { toast(removing ? "Rule removed." : "Rule saved. It's in force now.", "focus"); onDone(); }
    } catch (e) {
      setError(problem(e, "The rule couldn't be saved."));
    } finally {
      setBusy(false);
    }
  }

  const loosening = preview?.outcome === "loosening";
  const forbidden = preview?.outcome === "forbidden";
  const setRange = (i: number, next: TypedRange | null) => {
    setRanges(rs => (next ? rs.map((r, j) => (j === i ? next : r)) : rs.filter((_, j) => j !== i)));
    setEdited(true);
  };

  const plain = !target ? "Type a site like youtube.com, or an app like steam.exe."
    : tier === "blocked" ? `${target} is blocked all day, every day.`
    : scheduleProblem ? scheduleProblem
    : `${target}: ${describeSchedule(windows)}.${tame && !isApp ? " Recommendations, Shorts and autoplay stay hidden at other times." : ""}`;

  return (
    <div className="stack">
      <div className="row">
        <button type="button" className="btn quiet sm" onClick={onDone}>← Focus</button>
      </div>
      <div>
        <h2 className="page-title" style={{ fontSize: 24 }}>{existing ? "Edit a blocking rule" : "Add a blocking rule"}</h2>
        <p className="page-sub">Choose exactly what gets blocked and when.</p>
      </div>

      <div className="grid-2">
        <div className="card stack">
          <label className="field">
            <span className="field-label">Site or app</span>
            <input className="input" aria-label="Site or app" autoFocus={!seed.pattern} placeholder="youtube.com · reddit.com/r/all · steam.exe"
              value={pattern} onChange={e => setPattern(e.target.value)} />
          </label>
          {permanent && <p className="note">This is part of the built-in adult-content line, which can't be changed.</p>}

          <label className="field">
            <span className="field-label">When should it be blocked?</span>
            <select className="input" aria-label="When should it be blocked?" value={tier} onChange={e => { setTier(e.target.value as "scheduled" | "blocked"); setEdited(true); }}>
              <option value="scheduled">At scheduled times</option>
              <option value="blocked">Always</option>
            </select>
          </label>

          {tier === "scheduled" && (
            <>
              {existing?.tier === "scheduled" && !edited && !blockedRangesFrom(existing.windows) && (
                <p className="note">{`Currently ${describeSchedule(existing.windows).toLowerCase()}. Changing the days or times below replaces it.`}</p>
              )}
              <div className="field">
                <span className="field-label">Days</span>
                <div className="days" role="group" aria-label="Days">
                  {DAYS.map(d => (
                    <button key={d} type="button" aria-pressed={days.includes(d)} onClick={() => { setDays(DAYS.filter(x => (x === d ? !days.includes(d) : days.includes(x)))); setEdited(true); }}>
                      {DAY_SHORT[d]}
                    </button>
                  ))}
                </div>
              </div>
              <div className="field">
                <span className="field-label">Blocked time ranges</span>
                {ranges.map((r, i) => (
                  <div key={i} className="range-row">
                    <input className="input time" type="time" aria-label={`Range ${i + 1} from`} value={r.from} onChange={e => setRange(i, { ...r, from: e.target.value })} />
                    <span className="muted">to</span>
                    <input className="input time" type="time" aria-label={`Range ${i + 1} to`} value={r.to} onChange={e => setRange(i, { ...r, to: e.target.value })} />
                    {ranges.length > 1 && <button type="button" className="btn icon" aria-label={`Remove range ${i + 1}`} onClick={() => setRange(i, null)}><Icon name="close" size={14} /></button>}
                  </div>
                ))}
                <div><button type="button" className="btn quiet sm" onClick={() => { setRanges(rs => [...rs, { from: "15:00", to: "17:00" }]); setEdited(true); }}>+ Add another time range</button></div>
                <span className="field-hint">Local time. An end before the start runs past midnight.</span>
              </div>
              {!isApp && (
                <div className="setting" style={{ borderTop: "1px solid var(--line)" }}>
                  <div className="setting-text">
                    <p className="setting-title">Tame YouTube outside blocked hours</p>
                    <p className="setting-desc">Hides recommendations, Shorts and autoplay. Needs the browser extension. Not applied during breaks.</p>
                  </div>
                  <Toggle checked={tame} label="Tame YouTube outside blocked hours" onChange={setTame} />
                </div>
              )}
            </>
          )}

          {error && <p className="error-text" role="alert">{error}</p>}
          <div className="row">
            <button type="button" className={loosening ? "btn" : "btn primary"} disabled={!proposed || !preview || busy || forbidden || preview.outcome === "unchanged"}
              onClick={() => void submit(proposed)}>
              {busy ? "Saving…" : loosening ? "Save for tomorrow 06:00" : "Save rule"}
            </button>
            <button type="button" className="btn" onClick={onDone}>Cancel</button>
            <span className="spacer" />
            {existing && !permanent && (
              <button type="button" className="btn danger" disabled={busy}
                onClick={() => void submit(snapshot.rules.filter(r => r.id !== existing.id), true)}>Remove rule</button>
            )}
          </div>
        </div>

        <div className="stack">
          <div className={forbidden ? "plain-language forbidden" : loosening ? "plain-language loosening" : "plain-language"} aria-live="polite">
            <h3>In plain language</h3>
            <p>{plain}</p>
            {preview && preview.reasons.length > 0 && (
              <ul className="steps-list small">{preview.reasons.map((r, i) => <li key={i}>{r.description}</li>)}</ul>
            )}
            {loosening && <p><b>{`This makes blocking looser, so it applies ${whenLocal(preview.effectiveAtLocal)}.`}</b></p>}
            {preview?.outcome === "tightening" && <p><b>Stricter, so it starts right away.</b></p>}
          </div>
          <div className="card attention tight">
            <p className="card-title">Changing your promise?</p>
            <p className="small">Stricter blocking starts right away. Changes that make blocking looser take effect tomorrow at 06:00. You can cancel them before then.</p>
          </div>
        </div>
      </div>
    </div>
  );
}

/* ── Breaks ────────────────────────────────────────────────────────────────── */

function Breaks() {
  const toast = useToast();
  const nav = useNav();
  const [status, setStatus] = useState<BreakStatus | null>(null);
  const [planned, setPlanned] = useState<PlannedBreak[]>([]);
  const [sampledAt, setSampledAt] = useState(Date.now());
  const [reason, setReason] = useState("");
  const [minutes, setMinutes] = useState<number | null>(null);
  const [start, setStart] = useState("");
  const [end, setEnd] = useState("");
  const [note, setNote] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  useTick(1000);

  const load = useCallback(async () => {
    try {
      const [s, p] = await Promise.all([getBreaks(), getPlannedBreaks()]);
      setStatus(s);
      setPlanned(p);
      setSampledAt(Date.now());
      setError(null);
    } catch (e) {
      setError(problem(e, "Breaks couldn't be loaded."));
    }
  }, []);

  useEffect(() => {
    void load();
    const t = setInterval(() => void load(), 5000);
    return () => clearInterval(t);
  }, [load]);

  async function act(run: () => Promise<unknown>, done: string) {
    setBusy(true);
    setError(null);
    try {
      await run();
      await load();
      toast(done, "ok");
    } catch (e) {
      setError(problem(e, "That didn't work."));
    } finally {
      setBusy(false);
    }
  }

  if (!status) return error ? <p className="error-text" role="alert">{error}</p> : <p className="muted">Loading…</p>;

  const raw = status.state === "waiting" ? status.waitRemainingSeconds : status.remainingSeconds;
  const left = raw == null ? null : Math.max(0, raw - Math.floor((Date.now() - sampledAt) / 1000));
  const wait = status.nextWaitMinutes === null ? `waits until ${whenLocal(status.nextWaitUntilLocal)}` : status.nextWaitMinutes === 0 ? "starts right away" : `starts in ${status.nextWaitMinutes} minutes`;
  const lengths = [...new Set([10, 15, status.settings.lengthMinutes])].filter(m => m <= status.settings.lengthMinutes).sort((a, b) => a - b);

  return (
    <div className="grid-2">
      <section className="stack" aria-labelledby="break-now">
        {status.state === "idle" ? (
          <div className="card stack">
            <div>
              <h2 id="break-now" className="section-title">Take a break</h2>
              <p className="muted small" style={{ marginTop: 4 }}>{`Blocking pauses for a while and comes back on its own. Right now a break ${wait}.`}</p>
            </div>
            <label className="field">
              <span className="field-label">What's it for?</span>
              <input className="input" maxLength={500} aria-label="What's it for?" placeholder="Watching a lecture on YouTube" value={reason} onChange={e => setReason(e.target.value)} />
            </label>
            <div className="row" role="group" aria-label="Length">
              {lengths.map(m => <button key={m} type="button" className="chip accent" aria-pressed={(minutes ?? status.settings.lengthMinutes) === m} onClick={() => setMinutes(m)}>{`${m} min`}</button>)}
              <label className="row nowrap small muted">or
                <input className="input num" type="number" aria-label="Minutes" min={1} max={status.settings.lengthMinutes}
                  value={minutes ?? ""} placeholder={String(status.settings.lengthMinutes)}
                  onChange={e => setMinutes(e.target.value ? Math.max(1, Math.min(status.settings.lengthMinutes, Number(e.target.value))) : null)} />
                min</label>
            </div>
            <p className="note">Time away from the screen counts too. The adult-content line stays on.</p>
            {error && <p className="error-text" role="alert">{error}</p>}
            <div><button type="button" className="btn primary" disabled={busy || !reason.trim()}
              onClick={() => void act(() => requestBreak({ reason: reason.trim(), minutes: minutes && minutes < status.settings.lengthMinutes ? minutes : null }).then(() => setReason("")), status.nextWaitMinutes === 0 ? "Break started." : "Break requested. It starts after the wait.")}>
              {status.nextWaitMinutes === 0 ? "Start break" : "Request break"}
            </button></div>
          </div>
        ) : (
          <div className={status.state === "active" ? "hero resting" : "hero"}>
            <p className="hero-kicker">{status.state === "waiting" ? "Break requested · starts in" : status.planned ? "Planned break · ends in" : "On a break · ends in"}</p>
            <span className="countdown">{left === null ? "…" : countdown(left)}</span>
            {status.reason && <p className="hero-sub">{status.reason}</p>}
            {status.state === "active" && left !== null && left <= 300 && <p role="status"><b>Five minutes or less left.</b> Blocking comes back when the break ends.</p>}
            {status.state === "active" && left !== null && <p className="note">{`Ends at ${hhmm(new Date(Date.now() + left * 1000))}.`}</p>}
            <div className="hero-actions">
              <button type="button" className="btn" disabled={busy} onClick={() => void act(cancelBreak, status.state === "waiting" ? "Break cancelled." : "Break ended. Welcome back.")}>
                {status.state === "waiting" ? "Cancel request" : "End break early"}
              </button>
            </div>
          </div>
        )}
        <p className="note">{`Unplanned breaks in the last seven days: ${status.takenInLastSevenDays}. The wait grows a little with each one; planned breaks don't count. `}
          <button type="button" className="link-btn" onClick={() => nav.go("settings", "breaks")}>Break settings</button></p>
      </section>

      <section className="card stack-sm" aria-labelledby="planned-title">
        <h2 id="planned-title" className="card-title">Planned breaks</h2>
        <p className="note">{`Book time off ahead, from ${whenLocal(status.earliestPlannedStartLocal)}.`}</p>
        {planned.length === 0 ? <p className="muted">None booked.</p> : planned.map(p => (
          <div key={p.id} className="task" style={{ alignItems: "center" }}>
            <span className="task-body">{`${whenLocal(p.startLocal)} – ${hhmm(new Date(p.endLocal))}`}{p.note && <span className="task-meta">{p.note}</span>}</span>
            <button type="button" className="btn sm" disabled={busy} onClick={() => void act(() => cancelPlannedBreak(p.id), p.running ? "Break ended." : "Booking cancelled.")}>{p.running ? "End" : "Cancel"}</button>
          </div>
        ))}
        <div className="stack-sm" style={{ marginTop: 8 }}>
          <label className="field"><span className="field-label">Starts</span>
            <input className="input" type="datetime-local" min={status.earliestPlannedStartLocal.slice(0, 16)} value={start} onChange={e => setStart(e.target.value)} /></label>
          <label className="field"><span className="field-label">Ends</span>
            <input className="input" type="datetime-local" min={start} value={end} onChange={e => setEnd(e.target.value)} /></label>
          <input className="input" aria-label="Note" maxLength={500} placeholder="Movie night" value={note} onChange={e => setNote(e.target.value)} />
          <div><button type="button" className="btn" disabled={busy || !start || !end}
            onClick={() => {
              const ms = new Date(end).getTime() - new Date(start).getTime();
              if (ms <= 0 || ms > 86_400_000) { setError("Choose an end after the start, within 24 hours."); return; }
              void act(() => planBreak({ startLocal: start, endLocal: end, note: note.trim() || null }).then(() => { setStart(""); setEnd(""); setNote(""); }), "Break booked.");
            }}>Book break</button></div>
        </div>
      </section>
    </div>
  );
}

/* ── Pending changes ───────────────────────────────────────────────────────── */

function Changes({ requests, onChanged }: { requests: UnlockRequest[]; onChanged: () => void }) {
  const toast = useToast();

  async function cancel(r: UnlockRequest) {
    try {
      await abandonRequest(r.id);
      toast("Cancelled. Nothing changes.", "ok");
      onChanged();
    } catch (e) {
      toast(problem(e, "That couldn't be cancelled."), "error");
    }
  }

  if (requests.length === 0) {
    return <div className="empty-soft">Nothing waiting. Changes that make blocking looser appear here until tomorrow at 06:00, and you can cancel them.</div>;
  }

  return (
    <div className="stack">
      {requests.map(r => (
        <article key={r.id} className="card pending stack-sm">
          <div className="row between">
            <p className="card-title" style={{ margin: 0 }}>{`Applies ${whenLocal(r.effectiveAtLocal)}`}</p>
            <Pill tone="attention">{r.countdownRunning ? "Waiting" : "Paused: time not confirmed"}</Pill>
          </div>
          <ul className="steps-list">{r.classification.reasons.map((x, i) => <li key={i}>{x.description}</li>)}</ul>
          <p className="note">Until then, everything stays as it is. Cancelling keeps it that way.</p>
          <div><button type="button" className="btn" onClick={() => void cancel(r)}>Cancel this change</button></div>
        </article>
      ))}
    </div>
  );
}

/* ── Browsers ──────────────────────────────────────────────────────────────── */

function Browsers() {
  const { status } = useService();
  const seen = status?.extensions;
  const browsers: { name: string; url: string; at: string | null | undefined }[] = [
    { name: "Microsoft Edge", url: "edge://extensions", at: seen?.edgeLastSeenUtc },
    { name: "Google Chrome", url: "chrome://extensions", at: seen?.chromeLastSeenUtc },
  ];
  const recent = (iso: string | null | undefined) => !!iso && Date.now() - new Date(iso).getTime() < 10 * 60_000;

  return (
    <div className="stack">
      {browsers.map(b => (
        <div key={b.name} className="browser-card">
          <Icon name="globe" size={24} />
          <div style={{ flex: 1 }}>
            <p className="name">{b.name}</p>
            <p className="note">{recent(b.at) ? `Connected · last checked in at ${hhmm(new Date(b.at!))}` : b.at ? `Last seen ${whenLocal(b.at)}` : "Not seen yet"}</p>
          </div>
          <Pill tone={recent(b.at) ? "accent" : "attention"}>{recent(b.at) ? "Connected" : "Set up"}</Pill>
        </div>
      ))}
      <div className="card stack-sm">
        <p className="card-title">Setting up the extension</p>
        <ol className="steps-list">
          <li>In Edge open <code>edge://extensions</code>, or in Chrome <code>chrome://extensions</code>.</li>
          <li>Turn on <b>Developer mode</b>.</li>
          <li>Choose <b>Load unpacked</b> and pick <code>C:\Program Files\Follow-Through\extension</code>.</li>
        </ol>
        <p className="note">Firefox and other browsers are closed while blocking is on, since they can't be managed the same way.</p>
      </div>
    </div>
  );
}
