import { invoke, isTauri } from "@tauri-apps/api/core";
import type { Status } from "./api";

const SCREENS = ["now", "plan", "timer", "calendar", "rules", "new rule", "lock", "insight", "breaks"] as const;
export type Screen = (typeof SCREENS)[number];

export function Chrome({ status, screen, onNavigate, onToggleBlocking }: {
  status: Status | null; screen: Screen; onNavigate: (s: Screen) => void;
  onToggleBlocking: (on: boolean) => void;
}) {
  return <header className="app-header">
    <div className="app-meta">
      <span className="wordmark"><i />FOLLOW-THROUGH</span>
      <div className="service-strip">
        <span>SERVICE <b style={{ color: !status ? "var(--alert)" : status.enforcementActive ? "var(--accent)" : "var(--amber)" }}>
          {!status ? "OFFLINE" : status.enforcementActive ? "ENFORCING" : "RUNNING · NOT ENFORCING"}
        </b></span>
        <span title="Waits use this computer’s elapsed timer. Network time does not gate them.">WAITS <b>LOCAL TIMER</b></span>
        <span>EDGE + CHROME</span>
        {isTauri() &&
          <button type="button" className="blocking-switch" onClick={() => void invoke("set_mini_visible", { visible: true })}>
            Mini timer
          </button>}
        {status?.enforcementSwitchable &&
          <button type="button" className="blocking-switch" aria-pressed={status.enforcementActive}
            onClick={() => onToggleBlocking(!status.enforcementActive)}>
            {status.enforcementActive ? "Turn blocking off" : "Turn blocking on"}
          </button>}
      </div>
    </div>
    <nav aria-label="Main navigation" className="app-tabs">{SCREENS.map(s =>
      <button key={s} type="button" aria-current={s === screen ? "page" : undefined} onClick={() => onNavigate(s)}>{s}</button>
    )}</nav>
  </header>;
}
