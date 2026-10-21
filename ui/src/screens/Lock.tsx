/** LOCK ? service-confirmed waits on the machine?s own timer. */
import { useEffect, useState } from "react";
import {
  abandonRequest,
  cancelUninstall,
  getBreaks,
  getUninstall,
  getUnlockRequests,
  requestUninstall,
  type BreakStatus,
  type UninstallStatus,
  type UnlockRequest,
} from "../api";
import { Chip, Digit, Empty, Panel, Row } from "../components";
import { shortUtc, splitDuration } from "../time";

export function Lock({ onManageBreaks }: { onManageBreaks: () => void }) {
  const [requests, setRequests] = useState<UnlockRequest[] | null>(null);
  const [breaks, setBreaks] = useState<BreakStatus | null>(null);
  const [error, setError] = useState("");
  const [uninstall, setUninstall] = useState<UninstallStatus | null>(null);

  async function refresh() {
    const [r, l, u] = await Promise.all([getUnlockRequests(), getBreaks(), getUninstall()]);
    setRequests(r);
    setBreaks(l);
    setError("");
    setUninstall(u);
  }

  useEffect(() => {
    const poll = () => refresh().catch(e => setError(e instanceof Error ? e.message : "Lock settings could not be loaded."));
    void poll();
    // Polled rather than ticked locally. Every figure shown comes from the
    // service, so the display can only ever be as current as the service is.
    const timer = setInterval(() => void poll(), 10_000);
    return () => clearInterval(timer);
  }, []);

  return (
    <div className="stack">
      {error && <p role="alert" className="error">{error}</p>}
      {requests === null ? (
        <Panel title="Pending rule change">
          <Empty>Loading</Empty>
        </Panel>
      ) : requests.length === 0 ? (
        <Panel title="Pending rule change" footnote="Tightening never needs one">
          <Empty>No pending request</Empty>
          <p className="prose" style={{ margin: "10px 0 0", textAlign: "center" }}>
            Changes that loosen a restriction apply tomorrow at 06:00. They apply automatically once the wait is served.
          </p>
        </Panel>
      ) : (
        requests.map((request) => (
          <PendingRequest key={request.id} request={request} onChanged={() => void refresh()} />
        ))
      )}

      <div className="screen-split">
        <Panel title="Break settings" footnote="Shorter breaks and steeper waits apply immediately. Loosening applies tomorrow at 06:00.">
          <Row k="LENGTH">{breaks ? `${breaks.settings.lengthMinutes} minutes` : "Loading"}</Row>
          <Row k="WAIT TABLE">{breaks?.settings.waitMinutes.map(wait => wait === null ? "tomorrow" : String(wait)).join(", ") ?? "Loading"}</Row>
          {breaks?.pendingSettings && <p className="prose">Pending settings apply {breaks.pendingSettingsEffectiveAtLocal ? new Date(breaks.pendingSettingsEffectiveAtLocal).toLocaleString() : "tomorrow at 06:00"}.</p>}
          <button type="button" className="btn ghost" onClick={onManageBreaks}>Manage break settings</button>
        </Panel>

        <Uninstall status={uninstall} onChanged={() => void refresh()} />
      </div>
    </div>
  );
}

function PendingRequest({
  request,
  onChanged,
}: {
  request: UnlockRequest;
  onChanged: () => void;
}) {
  const elapsed = splitDuration(request.elapsedSeconds);
  const remaining = splitDuration(Math.max(0, request.requiredSeconds - request.elapsedSeconds));
  const running = request.countdownRunning;

  return (
    <Panel
      title="Pending rule change"
      warn={!running}
      aside={
        running ? (
          <Chip tone="on">
            <i className="dot" />
            Counting
          </Chip>
        ) : (
          <Chip tone="warn">
            <i className="dot" />
            Unconfirmed
          </Chip>
        )
      }
      footnote={
        running
          ? "Editing the request restarts its wait until tomorrow at 06:00"
          : "The service has not confirmed a current countdown"
      }
    >
      {request.effectiveAtLocal ? <p className="request-boundary">Applies {new Date(request.effectiveAtLocal).toLocaleString()}</p> : <div className="digits" style={{ marginBottom: 14 }}>
        <Digit value={remaining.days * 24 + remaining.hours} unit="HOURS" paused={!running} />
        <Digit value={remaining.minutes} unit="MIN" paused={!running} />
        <Digit value={remaining.seconds} unit="SEC" paused={!running} />
      </div>}

      <Row k="OPENED">{shortUtc(request.requestedAtTrustedUtc)}</Row>
      <Row k="ELAPSED">
        <span className="num" style={{ color: running ? undefined : "var(--amber)" }}>
          {`${elapsed.days * 24 + elapsed.hours}h ${elapsed.minutes}m`}
          {running ? "" : " · last confirmed"}
        </span>
      </Row>
      {!running ? (
        <Row k="THE WAIT">
          <span style={{ color: "var(--ok)" }}>Last service reading</span>
        </Row>
      ) : null}

      <div style={{ marginTop: 14 }}>
        <span className="label">Requested changes</span>
        <div style={{ marginTop: 8 }}>
          {request.classification.reasons.length === 0 ? (
            <Empty>No reasons reported</Empty>
          ) : (
            request.classification.reasons.map((reason, i) => (
              <div className="row" key={`${reason.kind}-${i}`}>
                <span className="v" style={{ textAlign: "left" }}>
                  {reason.description}
                </span>
                <Chip tone={reason.severity === "loosening" ? "warn" : "plain"}>
                  {reason.severity}
                </Chip>
              </div>
            ))
          )}
        </div>
      </div>

      <div className="cluster" style={{ marginTop: 14 }}>
        <button
          type="button"
          className="btn danger"
          onClick={async () => {
            await abandonRequest(request.id);
            onChanged();
          }}
        >
          Abandon request
        </button>
      </div>
    </Panel>
  );
}

/**
 * The uninstall request.
 *
 * Unlike the rule wait above, this one runs on the machine's own timer, so it
 * keeps counting with no internet. It still cannot be shortened by moving the
 * clock, because the timer never reads it. The figures come from the service,
 * which credits the wait every minute; nothing here counts on its own.
 */
function Uninstall({ status, onChanged }: { status: UninstallStatus | null; onChanged: () => void }) {
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);

  async function act(action: () => Promise<unknown>) {
    setBusy(true);
    try {
      await action();
      setConfirming(false);
      onChanged();
    } finally {
      setBusy(false);
    }
  }

  if (status === null) {
    return (
      <Panel title="Uninstall">
        <Empty>Loading</Empty>
      </Panel>
    );
  }

  if (status.state === "none") {
    return (
      <Panel title="Uninstall" footnote="One day. Counts offline. Cancel any time">
        <p className="prose" style={{ margin: 0 }}>
          Uninstalling removes everything at once: every rule and schedule, the permanent adult
          blocks, the browser extension and the background service. So it waits one day first.
        </p>
        <p className="prose" style={{ margin: "10px 0 0", color: "var(--text-3)" }}>
          The wait counts with or without internet. Changing the computer's clock does not shorten
          it. The service measures elapsed time on this computer.
        </p>

        {confirming ? (
          <div className="cluster" style={{ marginTop: 12 }}>
            <button type="button" className="btn danger" disabled={busy} onClick={() => void act(requestUninstall)}>
              Start the one day
            </button>
            <button type="button" className="btn ghost" disabled={busy} onClick={() => setConfirming(false)}>
              Keep everything
            </button>
          </div>
        ) : (
          <button type="button" className="btn ghost" style={{ marginTop: 12 }} onClick={() => setConfirming(true)}>
            Request uninstall
          </button>
        )}
      </Panel>
    );
  }

  const ready = status.state === "ready";
  const remaining = splitDuration(Math.max(0, status.requiredSeconds - status.elapsedSeconds));
  const lapse = splitDuration(status.readyWindowRemainingSeconds ?? 0);

  return (
    <Panel
      title="Uninstall requested"
      warn
      aside={
        <Chip tone={ready ? "stop" : "warn"}>
          <i className="dot" />
          {ready ? "Ready" : "Waiting"}
        </Chip>
      }
      footnote={
        ready
          ? "Lapses if not used, and a new request starts one day again"
          : "Counting on this computer, online or not"
      }
    >
      {ready ? (
        <>
          <p className="prose" style={{ margin: "0 0 12px", color: "var(--text-0)" }}>
            The one-day wait is served. The uninstall is available for:
          </p>
          <div className="digits" style={{ marginBottom: 14 }}>
            <Digit value={lapse.hours} unit="HOURS" />
            <Digit value={lapse.minutes} unit="MIN" />
          </div>
          <p className="prose" style={{ margin: "0 0 12px", color: "var(--text-4)" }}>
            The uninstaller that uses this is not built yet. It is part of the work done in the
            virtual machine.
          </p>
        </>
      ) : (
        <div className="digits" style={{ marginBottom: 14 }}>
          <Digit value={remaining.days} unit="DAYS" />
          <Digit value={remaining.hours} unit="HOURS" />
          <Digit value={remaining.minutes} unit="MIN" />
        </div>
      )}

      <Row k="REQUESTED">{shortUtc(status.requestedAtTrustedUtc)}</Row>
      <Row k="COUNTED SO FAR">
        <span className="num">{formatElapsed(status.elapsedSeconds)}</span>
      </Row>
      <Row k="TIME">
        {status.timeConfirmedOnline ? (
          <span style={{ color: "var(--ok)" }}>Confirmed online</span>
        ) : (
          <span style={{ color: "var(--amber)" }}>Offline · still counting</span>
        )}
      </Row>

      <div className="cluster" style={{ marginTop: 14 }}>
        <button type="button" className="btn" disabled={busy} onClick={() => void act(cancelUninstall)}>
          Cancel uninstall
        </button>
      </div>
    </Panel>
  );
}

function formatElapsed(seconds: number): string {
  const d = splitDuration(seconds);
  return `${d.days}d ${d.hours}h ${d.minutes}m`;
}
