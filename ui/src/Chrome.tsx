/**
 * The persistent app chrome: wordmark, tabs, and the status strip.
 *
 * The strip is where the three-state change lives. The mockup read SERVICE
 * RUNNING / TIME 4/4, which are binaries. The running service has states those
 * cannot express, and reporting them as "running" or "4/4" would tell you that
 * you are protected when you are not.
 *
 *   SERVICE  enforcing | running, not enforcing | offline
 *   TIME     trusted N/M | unconfirmed, meaning this machine cannot read the
 *            current time, not that any wait has stopped
 */
import type { Status } from "./api";

export const SCREENS = ["now", "timer", "calendar", "rules", "lock", "insight"] as const;
export type Screen = (typeof SCREENS)[number];

function serviceState(status: Status | null): { text: string; tone: string } {
  if (!status) return { text: "Offline", tone: "var(--alert)" };

  // enforcementActive is the service's own answer to "am I actually blocking
  // anything". Off by default, so this is the common case during development.
  return status.enforcementActive
    ? { text: "Enforcing", tone: "var(--ok)" }
    : { text: "Running · not enforcing", tone: "var(--amber)" };
}

function timeState(status: Status | null): { text: string; tone: string; title?: string } {
  if (!status) return { text: "—", tone: "var(--text-4)" };

  if (status.trustedTime !== "trusted") {
    // Not "paused". The remote store measures the wait on its own clock, so time
    // keeps passing whether or not this machine can see it. What is unknown here is
    // the current reading, not whether the clock is running.
    //
    // The two halves behave differently while this lasts, and the difference is
    // worth stating outright rather than leaving to be discovered: a wait is
    // unaffected, a schedule is running on a clock this machine controls.
    return {
      text: "Unconfirmed",
      tone: "var(--amber)",
      title:
        "This machine cannot confirm the time right now.\n\n"
        + "Waits are unaffected. They are measured by the server, so they keep "
        + "running whether or not this machine is online.\n\n"
        + "Scheduled windows are running on this machine's own clock until the "
        + "time is confirmed again. Every minute of that is recorded in the "
        + "Insight Log, along with how far the clock turned out to be off.",
    };
  }

  return { text: `Trusted · ${status.agreeingTimeSources}`, tone: "var(--ok)" };
}

export function Chrome({
  status,
  screen,
  onNavigate,
}: {
  status: Status | null;
  screen: Screen;
  onNavigate: (s: Screen) => void;
}) {
  const service = serviceState(status);
  const time = timeState(status);

  return (
    <header
      style={{
        borderBottom: "1px solid var(--line-3)",
        background: "var(--bg-2)",
        position: "sticky",
        top: "env(safe-area-inset-top, 0px)",
        zIndex: 10,
      }}
    >
      <div
        style={{
          display: "flex",
          alignItems: "center",
          gap: 18,
          flexWrap: "wrap",
          padding: "11px 14px",
        }}
      >
        <span
          style={{
            fontSize: 12,
            fontWeight: 700,
            letterSpacing: "0.2em",
            color: "var(--text-hi)",
          }}
        >
          FOLLOW&#8209;THROUGH
        </span>

        <nav style={{ display: "flex", flexWrap: "wrap", marginLeft: "auto" }}>
          {SCREENS.map((s) => {
            const selected = s === screen;
            return (
              <button
                key={s}
                type="button"
                onClick={() => onNavigate(s)}
                aria-current={selected ? "page" : undefined}
                style={{
                  padding: "5px 11px",
                  fontFamily: "var(--mono)",
                  fontSize: 9.5,
                  fontWeight: 600,
                  letterSpacing: "0.16em",
                  textTransform: "uppercase",
                  cursor: "pointer",
                  color: selected ? "var(--text-hi)" : "var(--text-4)",
                  border: `1px solid ${selected ? "var(--line-3)" : "transparent"}`,
                  background: selected ? "var(--bg-0)" : "transparent",
                }}
              >
                {s}
              </button>
            );
          })}
        </nav>
      </div>

      <div
        style={{
          display: "flex",
          flexWrap: "wrap",
          borderTop: "1px solid var(--line-2)",
        }}
      >
        <Stat k="Service" v={service.text} tone={service.tone} />
        <Stat k="Time" v={time.text} tone={time.tone} title={time.title} />
        <Stat
          k="Zone"
          v={status?.effectiveTimeZone ?? "—"}
          tone="var(--text-0)"
          title={
            status?.pendingTimeZone
              ? `A timezone change to ${status.pendingTimeZone} is pending and adopts after 24 hours.`
              : undefined
          }
        />
        {status?.pendingTimeZone ? (
          <Stat k="Zone change" v={`${status.pendingTimeZone} pending`} tone="var(--amber)" />
        ) : null}
      </div>
    </header>
  );
}

function Stat({
  k,
  v,
  tone,
  title,
}: {
  k: string;
  v: string;
  tone: string;
  title?: string;
}) {
  return (
    <div
      title={title}
      style={{
        display: "flex",
        alignItems: "center",
        gap: 8,
        padding: "8px 14px",
        borderRight: "1px solid var(--line-2)",
      }}
    >
      <span style={{ fontSize: 9.5, letterSpacing: "0.18em", color: "var(--text-4)" }}>
        {k.toUpperCase()}
      </span>
      <span
        className="num"
        style={{ fontSize: 10.5, fontWeight: 600, letterSpacing: "0.1em", color: tone }}
      >
        {v}
      </span>
    </div>
  );
}
