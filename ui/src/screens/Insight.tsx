/**
 * INSIGHT — the module the brief says decides whether the project succeeded.
 *
 * It has to answer two questions from stored data, and nothing else here
 * matters as much as those two answers being honest:
 *
 *   1. Is planned work getting finished more often?
 *   2. Is reliance on the blocker going down?
 *
 * Success is the second falling while the first holds. Reliance falling because
 * you stopped planning anything is not success, which is why the two are always
 * read together and never reported as a single score.
 *
 * Three rules keep it honest. A week with nothing planned has no completion
 * rate at all rather than a zero, because zero would read as total failure when
 * the truth is that nothing was asked. Fewer than two weeks of history gets no
 * verdict, because two points are what a direction needs. And the sample size
 * travels with every figure, so a 100% week made of one task cannot pass itself
 * off as a good one.
 */
import { useEffect, useState } from "react";
import {
  getInsightDaily,
  getInsightTrends,
  type InsightDay,
  type InsightTrends,
} from "../api";
import { Chip, Empty, Panel, Row } from "../components";
import { daysAgo, today } from "../time";

type Point = { periodStart: string; value: number; sampleSize?: number };

const RANGES = [
  { label: "28 days", days: 27 },
  { label: "90 days", days: 89 },
  { label: "180 days", days: 179 },
];

export function Insight() {
  const [range, setRange] = useState(RANGES[1]);
  const [trends, setTrends] = useState<InsightTrends | null>(null);
  const [days, setDays] = useState<InsightDay[] | null>(null);

  const from = daysAgo(range.days);
  const to = today();

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      const [t, d] = await Promise.all([getInsightTrends(from, to), getInsightDaily(from, to)]);
      if (cancelled) return;
      setTrends(t);
      setDays(d);
    })();
    return () => {
      cancelled = true;
    };
  }, [from, to]);

  const completion = trends?.completionRate.points ?? [];
  const reliance = trends?.blockerReliance.points ?? [];

  return (
    <div className="stack">
      <Panel
        title="The two questions"
        aside={
          <span className="cluster">
            {RANGES.map((r) => (
              <button
                key={r.label}
                type="button"
                className={r.label === range.label ? "btn" : "btn ghost"}
                onClick={() => setRange(r)}
              >
                {r.label}
              </button>
            ))}
          </span>
        }
        footnote="Weeks start on Monday"
      >
        {trends === null ? <Empty>Loading</Empty> : <TrendSummary completion={completion} reliance={reliance} />}
      </Panel>

      <div className="screen-split">
        <Panel
          title="Planned work finished"
          aside={completion.length ? <Chip>{`${completion.length} weeks`}</Chip> : undefined}
          footnote="Weeks with nothing planned are left out, not counted as zero"
        >
          <TrendChart
            points={completion}
            format={(v) => `${Math.round(v * 100)}%`}
            max={1}
            tone="var(--alert)"
            sampleLabel="tasks planned"
          />
        </Panel>

        <Panel
          title="Blocker reliance"
          aside={reliance.length ? <Chip>{`${reliance.length} weeks`}</Chip> : undefined}
          footnote="Blocks triggered, unlock requests opened, and tamper events"
        >
          <TrendChart
            points={reliance}
            format={(v) => String(Math.round(v))}
            tone="var(--accent)"
            sampleLabel="days recorded"
          />
        </Panel>
      </div>

      <Panel title="Day by day" aside={days ? <Chip>{`${days.length} days`}</Chip> : undefined}>
        <DailyTable days={days} />
      </Panel>
    </div>
  );
}

/** Neutral comparisons keep the record separate from a verdict. */
function TrendSummary({ completion, reliance }: { completion: Point[]; reliance: Point[] }) {
  const fullReliance = reliance.filter(point => point.sampleSize === undefined || point.sampleSize >= 7);
  const compare = (points: Point[], format: (value: number) => string) => {
    if (points.length < 2) return "Not enough weeks yet";
    return `${format(points[0].value)} → ${format(points[points.length - 1].value)}`;
  };
  return <>
    <p className="prose">Are planned tasks getting finished more often? Is reliance on the blocker going down?</p>
    <Row k="PLANNED WORK FINISHED">{compare(completion, value => `${Math.round(value * 100)}%`)}</Row>
    <Row k="BLOCKER EVENTS PER WEEK">{compare(fullReliance, value => String(Math.round(value)))}</Row>
    <p className="prose" style={{ margin: "14px 0 0" }}>First and last recorded weeks in the selected range. Partial weeks are excluded from the reliance comparison. No target, streak, or score.</p>
  </>;
}

/**
 * A weekly bar chart.
 *
 * Drawn rather than pulled from a library because it is thirty lines and the
 * page has no other use for one. Every label names a value the chart reaches,
 * every shape has an explicit fill, and the viewBox leaves room for the labels.
 */
function TrendChart({
  points,
  format,
  max,
  tone,
  sampleLabel,
}: {
  points: Point[];
  format: (v: number) => string;
  max?: number;
  tone: string;
  sampleLabel: string;
}) {
  if (points.length === 0) return <Empty>Nothing recorded yet</Empty>;

  const width = 320;
  const height = 110;
  const padTop = 14;
  const padBottom = 18;
  const plot = height - padTop - padBottom;

  const ceiling = max ?? Math.max(1, ...points.map((p) => p.value));
  const slot = width / points.length;
  const barWidth = Math.max(4, Math.min(26, slot * 0.6));

  const last = points[points.length - 1];

  return (
    <div>
      <svg
        className="trend"
        viewBox={`0 0 ${width} ${height}`}
        role="img"
        aria-label={`Weekly values, most recent ${format(last.value)}`}
        preserveAspectRatio="none"
      >
        {/* Baseline and ceiling, so a bar's height is readable against something. */}
        <line
          x1="0"
          y1={padTop + plot}
          x2={width}
          y2={padTop + plot}
          stroke="var(--line-2)"
          strokeWidth="1"
        />
        <line
          x1="0"
          y1={padTop}
          x2={width}
          y2={padTop}
          stroke="var(--line-1)"
          strokeWidth="1"
          strokeDasharray="2 3"
        />

        {points.map((p, i) => {
          const h = ceiling === 0 ? 0 : Math.max(1, (p.value / ceiling) * plot);
          const x = i * slot + (slot - barWidth) / 2;
          const y = padTop + plot - h;
          const recent = i === points.length - 1;
          return (
            <rect
              key={p.periodStart}
              x={x}
              y={y}
              width={barWidth}
              height={h}
              fill={recent ? tone : "var(--line-4)"}
            >
              <title>{`Week of ${p.periodStart}: ${format(p.value)}`}</title>
            </rect>
          );
        })}
      </svg>

      <div className="trend-legend">
        <span>{`Max ${format(ceiling)}`}</span>
        <span style={{ color: tone }}>{`Latest ${format(last.value)}`}</span>
      </div>

      <div style={{ marginTop: 12 }}>
        <Row k="LATEST WEEK">{`Week of ${last.periodStart}`}</Row>
        <Row k="SAMPLE">
          {last.sampleSize === undefined ? "—" : `${last.sampleSize} ${sampleLabel}`}
        </Row>
      </div>
    </div>
  );
}

function DailyTable({ days }: { days: InsightDay[] | null }) {
  if (days === null) return <Empty>Loading</Empty>;
  if (days.length === 0) return <Empty>No days recorded yet</Empty>;

  const recent = [...days].sort((a, b) => b.date.localeCompare(a.date)).slice(0, 30);

  return (
    <div className="table-wrap">
      <table className="grid-table">
        <thead>
          <tr>
            <th scope="col">Date</th>
            <th scope="col">Planned</th>
            <th scope="col">Done</th>
            <th scope="col">Sessions</th>
            <th scope="col">Blocks</th>
            <th scope="col">Requests</th>
            <th scope="col">Abandoned</th>
            <th scope="col">Tamper</th>
          </tr>
        </thead>
        <tbody>
          {recent.map((d) => (
            <tr key={d.date}>
              <td>{d.date}</td>
              <td>{d.tasksPlanned}</td>
              <td style={{ color: d.tasksCompleted > 0 ? "var(--text-hi)" : undefined }}>
                {d.tasksCompleted}
              </td>
              <td>{d.pomodoroSessionsCompleted}</td>
              <td>{d.blocksTriggered}</td>
              <td>{d.unlockRequestsOpened}</td>
              <td>{d.unlockRequestsAbandoned}</td>
              <td style={{ color: d.tamperEvents > 0 ? "var(--alert)" : undefined }}>
                {d.tamperEvents}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
