import type { Status } from "./api";

export const SCREENS = ["now", "timer", "calendar", "rules", "new rule", "lock", "insight", "breaks"] as const;
export type Screen = (typeof SCREENS)[number];

export function Chrome({ status, screen, onNavigate }: {
  status: Status | null; screen: Screen; onNavigate: (s: Screen) => void;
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
      </div>
    </div>
    <nav aria-label="Main navigation" className="app-tabs">{SCREENS.map(s =>
      <button key={s} type="button" aria-current={s === screen ? "page" : undefined} onClick={() => onNavigate(s)}>{s}</button>
    )}</nav>
  </header>;
}
