/**
 * "What now?": the one answer the day plan exists to give. Shows the block that is on
 * or next, and starts it with one click, which also starts the focus block.
 */
import { useEffect, useState } from "react";
import { getPlan, getSessions, startSession, type PlanBlock, type PomodoroSession } from "../api";
import { Panel } from "../components";
import { cue, sessionMinutesFor } from "../plan";
import { today } from "../time";

export function WhatNow({ onPlan }: { onPlan: () => void }) {
  const [blocks, setBlocks] = useState<PlanBlock[] | null>(null);
  const [running, setRunning] = useState<PomodoroSession | null>(null);
  const [busy, setBusy] = useState(false);
  const [, setTick] = useState(0);

  async function refresh() {
    const [plan, sessions] = await Promise.all([getPlan(today()), getSessions(today(), today())]);
    setBlocks(plan);
    setRunning(sessions.find(s => s.outcome === "running") ?? null);
  }

  useEffect(() => {
    void refresh().catch(() => undefined);
    const poll = setInterval(() => void refresh().catch(() => undefined), 15_000);
    const tick = setInterval(() => setTick(n => n + 1), 30_000);
    return () => { clearInterval(poll); clearInterval(tick); };
  }, []);

  if (blocks === null) return null;

  if (blocks.length === 0) {
    return (
      <Panel title="What now?">
        <p className="prose" style={{ margin: "0 0 12px" }}>No plan for today yet. Dump what's on your mind and let the app lay out your day.</p>
        <button type="button" className="btn" onClick={onPlan}>Plan my day</button>
      </Panel>
    );
  }

  const { current, next, untilNext } = cue(blocks);
  const target = current?.kind === "focus" ? current : next;

  async function start(block: PlanBlock) {
    setBusy(true);
    try {
      await startSession(sessionMinutesFor(block), "work", block.taskId ?? undefined);
      await refresh();
    } finally {
      setBusy(false);
    }
  }

  let headline: string;
  if (running) headline = running.phase === "work" ? "You're in a focus session. Keep going." : "You're on a break.";
  else if (current?.kind === "focus") headline = `Now: ${current.title}`;
  else if (current) headline = `${current.title} until ${current.end}`;
  else if (next) headline = `Next: ${next.title} at ${next.start}`;
  else headline = "That's everything planned for today.";

  return (
    <Panel title="What now?">
      <p className="what-now">{headline}</p>
      {!running && target && (
        <div className="cluster">
          <button type="button" className="btn" disabled={busy} onClick={() => void start(target)}>
            {target === current ? `Start ${target.title}` : untilNext <= 10 ? `Start ${target.title} now` : `Start ${target.title} early`}
          </button>
          {target !== current && <span className="dim">{`in ${untilNext} min`}</span>}
        </div>
      )}
      {!running && !target && <button type="button" className="btn ghost" onClick={onPlan}>Plan more</button>}
    </Panel>
  );
}
