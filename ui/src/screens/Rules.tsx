/**
 * RULES — the current rules, and the editor that tells you what a change costs
 * before you commit to it.
 *
 * The editor is the best idea in the design, wired to the classify endpoint. It
 * answers as you type and records nothing, so opening it and closing it can never
 * reset a countdown. Submitting is the only thing that changes anything, and even
 * then the service decides the outcome, not this screen.
 */
import { useEffect, useMemo, useRef, useState } from "react";
import {
  classify,
  getRules,
  propose,
  type ChangeClassification,
  type Rule,
  type RuleSetSnapshot,
} from "../api";
import { Chip, Empty, Panel, Row } from "../components";
import {
  DAYS,
  DAY_SHORT,
  blockedRangesFrom,
  describeSchedule,
  formatTime,
  parseTime,
  windowsForAllowed,
  windowsForBlocked,
  type Day,
} from "../schedule";

type Tier = "scheduled" | "blocked" | "permanent";

/** Whether the chosen hours are when the target is blocked, or the only time it is allowed. */
type Mode = "block" | "allow";

const WEEKDAYS: Day[] = ["monday", "tuesday", "wednesday", "thursday", "friday"];

/** A range as typed: two "HH:mm" strings. */
type TypedRange = { from: string; to: string };

const DAY_PRESETS: { label: string; days: Day[] }[] = [
  { label: "Every day", days: [...DAYS] },
  { label: "Weekdays", days: WEEKDAYS },
  { label: "Weekends", days: ["saturday", "sunday"] },
];

const TIER_TONE: Record<string, "on" | "stop" | "closed"> = {
  scheduled: "on",
  blocked: "stop",
  permanent: "closed",
};

export function Rules({ editorOnly = false, initialPattern = "", onEdit }: { editorOnly?: boolean; initialPattern?: string; onEdit?: (pattern: string) => void }) {
  const [snapshot, setSnapshot] = useState<RuleSetSnapshot | null>(null);
  const [error, setError] = useState<string | null>(null);

  async function refresh() {
    setSnapshot(await getRules());
  }

  useEffect(() => {
    void refresh();
  }, []);

  return (
    <div className="stack">
      <Panel
        title="Tightening asymmetry"
        footnote="Permanent tier is closed. Not user-assignable, no in-app removal path"
      >
        <div className="screen-split" style={{ gap: 14 }}>
          <Row k="TIGHTEN">
            <span style={{ color: "var(--ok)" }}>Instant, free</span>
          </Row>
          <Row k="LOOSEN">
            <span style={{ color: "var(--amber)" }}>Next morning</span>
          </Row>
        </div>
      </Panel>

      {!editorOnly && <Panel
        title="Rules"
        aside={snapshot ? <Chip>{`${snapshot.rules.length}`}</Chip> : undefined}
      >
        {snapshot === null ? (
          <Empty>Loading</Empty>
        ) : snapshot.rules.length === 0 ? (
          <Empty>No rules yet</Empty>
        ) : (
          <div style={{ overflowX: "auto" }}>
            <table style={{ width: "100%", borderCollapse: "collapse" }}>
              <thead>
                <tr>
                  {["Pattern", "Tier", "Window", "Safe search", "YouTube taming", ""].map((h) => (
                    <th
                      key={h}
                      style={{
                        textAlign: "left",
                        fontSize: 9.5,
                        letterSpacing: "0.18em",
                        textTransform: "uppercase",
                        color: "var(--text-4)",
                        fontWeight: 600,
                        padding: "8px 10px",
                        borderBottom: "1px solid var(--line-2)",
                        whiteSpace: "nowrap",
                      }}
                    >
                      {h}
                    </th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {snapshot.rules.map((rule) => (
                  <tr key={rule.id}>
                    <Td>{rule.pattern}</Td>
                    <Td>
                      <Chip tone={TIER_TONE[rule.tier] ?? "plain"}>{rule.tier}</Chip>
                    </Td>
                    <Td>
                      {rule.tier !== "scheduled" ? (
                        <span className="dim">Always blocked</span>
                      ) : (
                        describeSchedule(rule.windows)
                      )}
                    </Td>
                    <Td>{rule.safeSearch ? <Chip tone="on">On</Chip> : <span className="dim">—</span>}</Td>
                    <Td>{rule.tameYouTube ? <Chip tone="on">On</Chip> : "Off"}</Td>
                    <Td>{rule.tier === "permanent" ? "No path" : <button type="button" className="btn ghost" onClick={() => onEdit?.(rule.pattern)}>Edit rule</button>}</Td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </Panel>}

      {snapshot && editorOnly ? (
        <RuleEditor
          snapshot={snapshot}
          initialPattern={initialPattern}
          onApplied={() => {
            setError(null);
            void refresh();
          }}
          onError={setError}
        />
      ) : null}

      {error ? (
        <Panel title="Could not submit" warn>
          <p className="prose" style={{ margin: 0 }}>
            {error}
          </p>
        </Panel>
      ) : null}
    </div>
  );
}

function Td({ children }: { children: React.ReactNode }) {
  return (
    <td
      style={{
        padding: "9px 10px",
        borderBottom: "1px solid var(--line-1)",
        color: "var(--text-1)",
        fontSize: 11.5,
      }}
    >
      {children}
    </td>
  );
}

/**
 * The editor. Adding a rule is a tightening and applies at once; anything that
 * would permit something new becomes a request. The preview says which, in the
 * service's own words, before you press anything.
 */
function RuleEditor({
  snapshot,
  initialPattern,
  onApplied,
  onError,
}: {
  snapshot: RuleSetSnapshot;
  initialPattern: string;
  onApplied: () => void;
  onError: (message: string) => void;
}) {
  const initialRule = snapshot.rules.find(rule => rule.pattern === initialPattern);
  // An existing schedule opens as the blocked hours it was written as, when it can
  // be read that way; otherwise as its first allowed window, as before.
  const initialBlocked = initialRule?.tier === "scheduled" ? blockedRangesFrom(initialRule.windows) : null;
  const [pattern, setPattern] = useState(initialPattern);
  const [tier, setTier] = useState<Tier>(initialRule?.tier ?? "blocked");
  const [mode, setMode] = useState<Mode>(initialRule && !initialBlocked ? "allow" : "block");
  const [days, setDays] = useState<Day[]>(
    initialBlocked?.days
      ?? (initialRule?.windows.length ? [...new Set(initialRule.windows.map(window => window.day))] : WEEKDAYS));
  const [ranges, setRanges] = useState<TypedRange[]>(
    initialBlocked?.ranges.map(r => ({ from: formatTime(r.start), to: formatTime(r.end) }))
      ?? [{ from: initialRule?.windows[0]?.start ?? "09:00", to: initialRule?.windows[0]?.end ?? "17:00" }]);
  const [scheduleEdited, setScheduleEdited] = useState(false);
  const [tamingOverride, setTamingOverride] = useState<{ pattern: string; enabled: boolean } | null>(null);
  const [preview, setPreview] = useState<ChangeClassification | null>(null);
  const [busy, setBusy] = useState(false);
  const debounce = useRef<number | undefined>(undefined);

  const trimmed = pattern.trim().toLowerCase();

  // An existing rule for the same target is replaced rather than duplicated, so
  // this editor also changes a schedule. The preview then says whether the new
  // hours are tighter (instant) or looser (the next morning).
  const existing = snapshot.rules.find((rule) => rule.pattern.toLowerCase() === trimmed) ?? null;
  const tameYouTube = tamingOverride?.pattern === trimmed ? tamingOverride.enabled : existing?.tameYouTube ?? false;

  const scheduleProblem = useMemo(() => {
    if (tier !== "scheduled") return null;
    if (days.length === 0) return "Pick at least one day.";
    if (ranges.some(r => parseTime(r.from) === null || parseTime(r.to) === null)) return "Enter both times in every range.";
    return null;
  }, [tier, days, ranges]);

  const windows = useMemo(() => {
    if (tier !== "scheduled" || scheduleProblem) return [];
    if (existing && !scheduleEdited && existing.tier === tier) return existing.windows;
    const parsed = ranges.map(r => ({ start: parseTime(r.from)!, end: parseTime(r.to)! }));
    return mode === "block" ? windowsForBlocked(days, parsed) : windowsForAllowed(days, parsed);
  }, [tier, scheduleProblem, mode, days, ranges, existing, scheduleEdited]);

  const proposed = useMemo<Rule[] | null>(() => {
    if (!trimmed || scheduleProblem) return null;

    const rule: Rule = {
      id: existing?.id ?? `ui-${trimmed}`,
      kind: trimmed.endsWith(".exe") ? "application" : "website",
      pattern: trimmed,
      tier,
      windows,
      safeSearch: existing?.safeSearch ?? false,
      tameYouTube: tier === "scheduled" && !trimmed.endsWith(".exe") && tameYouTube,
      budgetMinutes: existing?.budgetMinutes ?? null,
      createdAtUtc: existing?.createdAtUtc ?? new Date().toISOString(),
    };

    return existing
      ? snapshot.rules.map((r) => (r.id === existing.id ? rule : r))
      : [...snapshot.rules, rule];
  }, [trimmed, scheduleProblem, existing, tier, windows, snapshot, tameYouTube]);

  function editRange(index: number, next: TypedRange | null) {
    setRanges(current => next === null
      ? current.filter((_, i) => i !== index)
      : current.map((r, i) => (i === index ? next : r)));
    setScheduleEdited(true);
  }

  // Debounced so it answers as you type without a request per keystroke. It
  // records nothing, so calling it often is free.
  useEffect(() => {
    window.clearTimeout(debounce.current);
    let cancelled = false;
    setPreview(null);

    if (!proposed) {
      setPreview(null);
      return;
    }

    debounce.current = window.setTimeout(() => {
      void classify(proposed, snapshot.version).then(value => { if (!cancelled) setPreview(value); }).catch(() => { if (!cancelled) setPreview(null); });
    }, 250);

    return () => { cancelled = true; window.clearTimeout(debounce.current); };
  }, [proposed, snapshot.version]);

  const loosening = preview?.outcome === "loosening";
  const forbidden = preview?.outcome === "forbidden";

  async function submit() {
    if (!proposed) return;
    setBusy(true);
    try {
      const result = await propose(proposed, snapshot.version);
      if (result.status === "conflict") {
        onError(result.message);
      } else if (result.status === "rejected") {
        onError(result.classification.reasons.map(reason => reason.description).join(" ") || "The service refused this change.");
      } else {
        setPattern("");
        onApplied();
      }
    } catch (e) {
      onError(e instanceof Error ? e.message : "Something went wrong.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel
      title="New rule"
      warn={loosening || forbidden}
      aside={
        preview ? (
          <Chip tone={forbidden ? "stop" : loosening ? "warn" : "on"}>{preview.outcome}</Chip>
        ) : undefined
      }
      footnote={
        loosening
          ? "Loosening requires the wait. Nothing is recorded until you submit"
          : "Tightening is instant and free"
      }
    >
      <div className="stack">
        <div>
          <label className="label" htmlFor="rule-pattern">
            URL pattern or process name
          </label>
          <input
            id="rule-pattern"
            className="input"
            style={{ marginTop: 6 }}
            placeholder="youtube.com  ·  reddit.com/r/all  ·  steam.exe"
            value={pattern}
            onChange={(e) => setPattern(e.target.value)}
          />
        </div>

        <div>
          <span className="label">Tier</span>
          <div className="cluster" style={{ marginTop: 6 }}>
            {(["scheduled", "blocked"] as Tier[]).map((t) => (
              <button
                key={t}
                type="button"
                onClick={() => { setTier(t); setScheduleEdited(true); }}
                style={{ background: "none", border: 0, padding: 0, cursor: "pointer" }}
              >
                <Chip tone={tier === t ? "on" : "plain"}>{t}</Chip>
              </button>
            ))}
            <span title="Seeded by the system for adult content. Not assignable here, by design.">
              <Chip tone="closed">Permanent — closed</Chip>
            </span>
          </div>
        </div>

        {existing ? (
          <p className="prose" style={{ margin: 0, color: "var(--text-3)" }}>
            {`Replaces the existing rule for ${existing.pattern}, which is currently ${
              existing.tier === "scheduled"
                ? describeSchedule(existing.windows).toLowerCase()
                : "always blocked"
            }.`}
          </p>
        ) : null}

        {tier === "scheduled" ? (
          <>
            <div>
              <span className="label">These hours are when it is</span>
              <div className="cluster" style={{ marginTop: 6 }}>
                <button
                  type="button"
                  className={mode === "block" ? "btn" : "btn ghost"}
                  aria-pressed={mode === "block"}
                  onClick={() => { setMode("block"); setScheduleEdited(true); }}
                >
                  Blocked
                </button>
                <button
                  type="button"
                  className={mode === "allow" ? "btn" : "btn ghost"}
                  aria-pressed={mode === "allow"}
                  onClick={() => { setMode("allow"); setScheduleEdited(true); }}
                >
                  Allowed, and blocked the rest of the time
                </button>
              </div>
            </div>

            <div>
              <span className="label">Days</span>
              <div className="cluster" style={{ marginTop: 6 }}>
                {DAYS.map((day) => {
                  const on = days.includes(day);
                  return (
                    <button
                      key={day}
                      type="button"
                      className={on ? "btn" : "btn ghost"}
                      aria-pressed={on}
                      style={{ minWidth: 48 }}
                      onClick={() => {
                        setDays(DAYS.filter((d) => (d === day ? !on : days.includes(d))));
                        setScheduleEdited(true);
                      }}
                    >
                      {DAY_SHORT[day]}
                    </button>
                  );
                })}
              </div>
              <div className="cluster" style={{ marginTop: 6 }}>
                {DAY_PRESETS.map((preset) => (
                  <button
                    key={preset.label}
                    type="button"
                    className="btn ghost"
                    style={{ fontSize: 10 }}
                    onClick={() => { setDays(preset.days); setScheduleEdited(true); }}
                  >
                    {preset.label}
                  </button>
                ))}
              </div>
            </div>

            <div>
              <span className="label">{mode === "block" ? "Blocked hours" : "Allowed hours"}</span>
              {ranges.map((range, index) => (
                <div key={index} className="cluster" style={{ marginTop: 6, flexWrap: "nowrap" }}>
                  <input
                    aria-label={`Range ${index + 1} from`}
                    className="input"
                    type="time"
                    style={{ width: 120 }}
                    value={range.from}
                    onChange={(e) => editRange(index, { ...range, from: e.target.value })}
                  />
                  <span className="dim">to</span>
                  <input
                    aria-label={`Range ${index + 1} to`}
                    className="input"
                    type="time"
                    style={{ width: 120 }}
                    value={range.to}
                    onChange={(e) => editRange(index, { ...range, to: e.target.value })}
                  />
                  {ranges.length > 1 && (
                    <button type="button" className="btn ghost" aria-label={`Remove range ${index + 1}`}
                      onClick={() => editRange(index, null)}>
                      Remove
                    </button>
                  )}
                </div>
              ))}
              <button type="button" className="btn ghost" style={{ marginTop: 6 }}
                onClick={() => { setRanges(current => [...current, { from: "15:00", to: "17:00" }]); setScheduleEdited(true); }}>
                + Add another time
              </button>
              <p className="prose" style={{ margin: "6px 0 0", color: "var(--text-4)" }}>
                Local time on this computer. An end before the start runs past midnight; the same start and end means the whole day.
              </p>
            </div>
            <Row k="SCHEDULE">
              {scheduleProblem ? (
                <span style={{ color: "var(--amber)" }}>{scheduleProblem}</span>
              ) : (
                describeSchedule(windows)
              )}
            </Row>
          </>
        ) : null}

        {tier === "scheduled" && !trimmed.endsWith(".exe") && <label className="taming-option">
          <input type="checkbox" checked={tameYouTube} disabled={trimmed.endsWith(".exe")}
            onChange={e => setTamingOverride({ pattern: trimmed, enabled: e.target.checked })} />
          <span>Tame YouTube whenever it is not blocked
            <small>Hides recommendations, end screens and Shorts, and turns off autoplay outside the blocked hours. Needs the browser extension. Does not apply during breaks. Turning it off waits until the next morning.</small>
          </span>
        </label>}

        {preview ? (
          <div
            style={{
              border: `1px solid ${
                forbidden ? "var(--alert-line)" : loosening ? "var(--amber-line)" : "var(--accent-line)"
              }`,
              background: forbidden ? "transparent" : loosening ? "var(--amber-bg)" : "var(--accent-bg)",
              padding: "11px 12px",
            }}
          >
            <div
              className="label"
              style={{
                color: forbidden ? "var(--alert)" : loosening ? "var(--amber)" : "var(--accent)",
              }}
            >
              What this rule will do
            </div>
            {preview.reasons.length === 0 ? (
              <p className="prose" style={{ margin: "7px 0 0", color: "var(--text-0)" }}>
                Nothing changes.
              </p>
            ) : (
              preview.reasons.map((reason, i) => (
                <p
                  key={`${reason.kind}-${i}`}
                  className="prose"
                  style={{ margin: "7px 0 0", color: "var(--text-0)" }}
                >
                  {reason.description}
                </p>
              ))
            )}
            {preview.requiresWait ? (
              <p className="prose" style={{ margin: "9px 0 0", color: "var(--amber)" }}>
                {preview.effectiveAtLocal ? `Applies ${new Date(preview.effectiveAtLocal).toLocaleString()}.` : "Applies tomorrow at 06:00."} Editing the request restarts the wait.
              </p>
            ) : null}
          </div>
        ) : null}

        <button
          type="button"
          className={loosening ? "btn ghost" : "btn"}
          disabled={!proposed || !preview || busy || forbidden}
          onClick={() => void submit()}
        >
          {forbidden
            ? "Refused"
            : loosening
              ? "Request — applies next morning"
              : "Apply now"}
        </button>
      </div>
    </Panel>
  );
}
