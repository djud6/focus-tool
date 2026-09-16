/**
 * LOCK — the pending request and its seven day wait.
 *
 * This is the screen where the design had to change, and the change is not
 * cosmetic.
 *
 * The wait is measured by the remote store, on its clock, from the moment the
 * request was opened. Being offline does not stop it: time passes on the server
 * regardless of whether this machine can see it.
 *
 * So this screen never animates a countdown on the local clock. It shows the last
 * figure the server confirmed. When that figure cannot be refreshed the digits go
 * amber and the panel says the wait is still running but this reading is stale,
 * which is the truth, rather than implying the clock stopped.
 */
import { useEffect, useState } from "react";
import {
  abandonRequest,
  getLock,
  getUnlockRequests,
  type LockState,
  type Status,
  type UnlockRequest,
} from "../api";
import { Chip, Digit, Empty, Panel, Row } from "../components";
import { shortUtc, splitDuration } from "../time";

export function Lock({ status }: { status: Status | null }) {
  const [requests, setRequests] = useState<UnlockRequest[] | null>(null);
  const [lock, setLock] = useState<LockState | null>(null);

  async function refresh() {
    const [r, l] = await Promise.all([getUnlockRequests(), getLock()]);
    setRequests(r);
    setLock(l);
  }

  useEffect(() => {
    void refresh();
    // Polled rather than ticked locally. Every figure shown comes from the
    // service, so the display can only ever be as current as the service is.
    const timer = setInterval(() => void refresh(), 10_000);
    return () => clearInterval(timer);
  }, []);

  return (
    <div className="stack">
      {requests === null ? (
        <Panel title="Pending edit window request">
          <Empty>Loading</Empty>
        </Panel>
      ) : requests.length === 0 ? (
        <Panel title="Pending edit window request" footnote="Tightening never needs one">
          <Empty>No pending request</Empty>
          <p className="prose" style={{ margin: "10px 0 0", textAlign: "center" }}>
            A change that loosens a restriction opens one of these and starts the seven days.
          </p>
        </Panel>
      ) : (
        requests.map((request) => (
          <PendingRequest key={request.id} request={request} onChanged={() => void refresh()} />
        ))
      )}

      <div className="screen-split">
        <Panel title="Commitment code">
          <Row k="CODE SET">
            {lock === null ? "—" : lock.codeIsSet ? <Chip tone="ok">Yes</Chip> : <Chip tone="warn">Not yet</Chip>}
          </Row>
          <Row k="EDIT WINDOW">
            {lock === null ? (
              "—"
            ) : lock.editWindowOpen ? (
              <Chip tone="warn">Open</Chip>
            ) : (
              <Chip>Closed</Chip>
            )}
          </Row>
          {lock?.editWindowClosesAtTrustedUtc ? (
            <Row k="CLOSES">{shortUtc(lock.editWindowClosesAtTrustedUtc)}</Row>
          ) : null}
          <p className="prose" style={{ margin: "12px 0 0" }}>
            {lock?.codeIsSet
              ? "The code is typed blind and is not recoverable. Time is the way out, not the code."
              : "Nothing is locked until a code is set. Configure your rules first, then lock."}
          </p>
        </Panel>

        <Panel title="Uninstall" footnote="Not yet available">
          <p className="prose" style={{ margin: 0 }}>
            Uninstalling loosens every restriction at once, so it goes through the same seven day
            wait as any other loosening.
          </p>
          <p className="prose" style={{ margin: "10px 0 0", color: "var(--text-4)" }}>
            The wait-gated path is not built yet. Until it is, removal is the install script in
            tools/install, which is the developer and virtual machine route.
          </p>
          <button type="button" className="btn ghost" disabled style={{ marginTop: 12 }}>
            Request uninstall
          </button>
        </Panel>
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
  const complete = request.elapsedSeconds >= request.requiredSeconds;

  return (
    <Panel
      title="Pending edit window request"
      warn={!running}
      aside={
        complete ? (
          <Chip tone="ok">
            <i className="dot" />
            Served
          </Chip>
        ) : running ? (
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
          ? "Editing the request restarts the seven days"
          : "The wait is still running on the server. This figure is the last one confirmed"
      }
    >
      <div className="digits" style={{ marginBottom: 14 }}>
        <Digit value={remaining.days} unit="DAYS" paused={!running} />
        <Digit value={remaining.hours} unit="HOURS" paused={!running} />
        <Digit value={remaining.minutes} unit="MIN" paused={!running} />
        <Digit value={remaining.seconds} unit="SEC" paused={!running} />
      </div>

      <Row k="OPENED">{shortUtc(request.requestedAtTrustedUtc)}</Row>
      <Row k="ELAPSED">
        <span className="num" style={{ color: running ? undefined : "var(--amber)" }}>
          {`${elapsed.days}d ${elapsed.hours}h ${elapsed.minutes}m`}
          {running ? "" : " · last confirmed"}
        </span>
      </Row>
      {!running ? (
        <Row k="THE WAIT">
          <span style={{ color: "var(--ok)" }}>Still running on the server</span>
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
