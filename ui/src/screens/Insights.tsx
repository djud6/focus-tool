/**
 * INSIGHTS: what happened, without judgment.
 *
 * Starting planned work matters more here than total hours, and the one trend the
 * project exists to move is reliance on the blocker: it should fall while finishing
 * things holds. No streaks, no scores, no red.
 */
import { useEffect, useState } from "react";
import {
  getBreaks, getInsightDaily, getInsightTrends, getPlan, getSessions, getTasks,
  type InsightDay, type InsightTrends, type PlanBlock, type PomodoroSession, type Task,
} from "../api";
import { setPrefs, usePrefs } from "../prefs";
import { useNav } from "../service";
import { estimateRatio } from "../suggestions";
import { daysAgo, toApiDate, today } from "../time";
import { duration, problem } from "../ui";

type Week = {
  dates: string[];
  plans: PlanBlock[][];
  sessions: PomodoroSession[];
  tasks: Task[];
  daily: InsightDay[];
  trends: InsightTrends | null;
  breaks: number | null;
};

const minutesBetween = (a: string, b: string) => (new Date(b).getTime() - new Date(a).getTime()) / 60_000;

export function Insights() {
  const nav = useNav();
  const prefs = usePrefs();
  const [week, setWeek] = useState<Week | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    const dates = Array.from({ length: 7 }, (_, i) => daysAgo(6 - i));
    void Promise.all([
      Promise.all(dates.map(d => getPlan(d))),
      getSessions(dates[0], today()),
      Promise.all(dates.map(d => getTasks(d))).then(l => l.flat()),
      getInsightDaily(dates[0], today()),
      getInsightTrends(daysAgo(34), today()).catch(() => null),
      getBreaks().then(b => b.takenInLastSevenDays).catch(() => null),
    ]).then(([plans, sessions, tasks, daily, trends, breaks]) => setWeek({ dates, plans, sessions, tasks, daily, trends, breaks }))
      .catch(e => setError(problem(e, "Insights couldn't be loaded.")));
  }, []);

  if (error) return <div className="page"><h1 className="page-title">Insights</h1><p className="error-text" role="alert">{error}</p></div>;
  if (!week) return <div className="page"><h1 className="page-title">Small steps add up.</h1><p className="muted">Loading your week…</p></div>;

  const work = week.sessions.filter(s => s.phase === "work");
  const dayOf = (s: PomodoroSession) => toApiDate(new Date(s.startedAtUtc));
  const perDay = week.dates.map((d, i) => {
    const planned = week.plans[i].filter(b => b.kind === "focus").length;
    const started = work.filter(s => dayOf(s) === d).length;
    return { date: d, planned, started: planned ? Math.min(started, planned) : started };
  });
  const planned = perDay.reduce((s, d) => s + d.planned, 0);
  const startedOfPlanned = perDay.reduce((s, d) => s + (d.planned ? d.started : 0), 0);
  const focused = work.reduce((s, x) => s + (x.endedAtUtc ? minutesBetween(x.startedAtUtc, x.endedAtUtc) : 0), 0);
  const finished = week.tasks.filter(t => t.status === "completed").length;
  const blocked = week.daily.reduce((s, d) => s + d.blocksTriggered, 0);
  const max = Math.max(1, ...perDay.map(d => Math.max(d.planned, d.started)));

  const ratio = estimateRatio(week.tasks.filter(t => t.status === "completed" && t.estimateMinutes).map(t => ({
    estimate: t.estimateMinutes!,
    tracked: work.filter(s => s.taskId === t.id && s.endedAtUtc).reduce((m, s) => m + minutesBetween(s.startedAtUtc, s.endedAtUtc!), 0),
  })));

  const reliance = week.trends?.blockerReliance.points ?? [];
  const completion = week.trends?.completionRate.points ?? [];

  return (
    <div className="page">
      <header>
        <h1 className="page-title">Small steps add up.</h1>
        <p className="page-sub">A look at the last seven days, without judgment.</p>
      </header>

      <div className="grid-3">
        <div className="card">
          <p className="stat-label">Planned work started</p>
          <p className="stat-value">{planned ? `${startedOfPlanned} of ${planned}` : work.length}</p>
          <p className="note">{planned ? "Focus blocks you began from a plan" : "Focus blocks started. Plan a day to see this against a plan."}</p>
        </div>
        <div className="card">
          <p className="stat-label">Focused time</p>
          <p className="stat-value">{duration(focused)}</p>
          <p className="note">{`Across ${work.length} session${work.length === 1 ? "" : "s"}`}</p>
        </div>
        <div className="card">
          <p className="stat-label">Tasks finished</p>
          <p className="stat-value">{finished}</p>
          <p className="note">You decide when a task is done.</p>
        </div>
      </div>

      <div className="grid-2">
        <section className="card" aria-labelledby="bars-title">
          <h2 id="bars-title" className="card-title">Planned and started</h2>
          <p className="note">Focus blocks per day · last 7 days</p>
          <div className="bars" role="img" aria-label={perDay.map(d => `${d.date}: ${d.started} started of ${d.planned} planned`).join("; ")}>
            {perDay.map(d => (
              <div key={d.date} className="bar-pair">
                <span className="bar" style={{ height: `${(d.planned / max) * 100}%` }} />
                <span className="bar started" style={{ height: `${(d.started / max) * 100}%` }} />
              </div>
            ))}
          </div>
          <div className="bar-labels">{perDay.map(d => <span key={d.date}>{new Date(`${d.date}T12:00:00`).toLocaleDateString(undefined, { weekday: "short" }).slice(0, 2)}</span>)}</div>
          <div className="legend"><span><i style={{ background: "var(--accent)" }} />Started</span><span><i style={{ background: "var(--surface-3)" }} />Planned</span></div>
        </section>

        <section className="card stack-sm" aria-labelledby="estimates-title">
          <h2 id="estimates-title" className="card-title">Estimates</h2>
          {ratio === null ? (
            <p className="muted">After a few finished tasks with estimates and tracked time, this shows how your estimates compare.</p>
          ) : (
            <>
              <p>{ratio > 1.1 ? `Your tracked work is usually about ${ratio}× your estimate.` : ratio < 0.9 ? `You tend to finish in about ${ratio}× your estimate.` : "Your estimates are close to how long things take."}</p>
              {Math.abs(ratio - 1) > 0.15 && (prefs.estimateFactor === ratio ? (
                <div className="card accent tight row between"><span className="small">{`New plans use ${ratio}× your estimates.`}</span>
                  <button type="button" className="btn sm" onClick={() => setPrefs({ estimateFactor: null })}>Stop adjusting</button></div>
              ) : (
                <div className="suggestion">
                  <p className="text" style={{ fontSize: 14 }}>Plan with adjusted estimates? Your original estimates stay visible.</p>
                  <div className="row">
                    <button type="button" className="btn primary sm" onClick={() => setPrefs({ estimateFactor: ratio })}>Accept</button>
                    <button type="button" className="btn sm" onClick={() => setPrefs({ estimateFactor: null })}>Not now</button>
                  </div>
                </div>
              ))}
            </>
          )}
        </section>
      </div>

      <div className="grid-2">
        <section className="card stack-sm" aria-labelledby="blocked-title">
          <h2 id="blocked-title" className="card-title">Blocked visits and breaks</h2>
          <p>{blocked === 0 ? "Nothing was blocked this week." : `A blocked page came up ${blocked} time${blocked === 1 ? "" : "s"} this week.`}
            {week.breaks !== null && ` ${week.breaks} unplanned break${week.breaks === 1 ? "" : "s"}.`} Just an observation, not a score.</p>
          {reliance.length > 1 && (
            <p className="note">{`Reliance on blocking, weekly: ${reliance.map(p => Math.round(p.value)).join(" → ")}${completion.length ? ` · tasks finished: ${completion.map(p => `${Math.round(p.value * 100)}%`).join(" → ")}` : ""}. The hope is the first falls while the second holds.`}</p>
          )}
          <div><button type="button" className="btn sm" onClick={() => nav.go("focus")}>See protection settings</button></div>
        </section>
        <section className="card stack-sm" aria-labelledby="review-title">
          <h2 id="review-title" className="card-title">Daily review</h2>
          <p className="muted">Look back at what got done and carry unfinished tasks forward.</p>
          <div><button type="button" className="btn sm" onClick={nav.openReview}>Open 2-minute review</button></div>
        </section>
      </div>
    </div>
  );
}
