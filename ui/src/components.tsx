/**
 * The repeating idioms from the design: panel, row, chip, button, digit box,
 * log row. Everything on every screen is built from these, so the edges,
 * baselines and inner padding match from one screen to the next.
 */
import type { ReactNode } from "react";

export function Panel({
  title,
  aside,
  footnote,
  warn,
  children,
}: {
  title: string;
  aside?: ReactNode;
  footnote?: string;
  warn?: boolean;
  children: ReactNode;
}) {
  return (
    <section className={warn ? "panel warn" : "panel"}>
      <header>
        <span className="label">{title}</span>
        {aside}
      </header>
      <div className="body">{children}</div>
      {footnote ? <footer>{footnote}</footer> : null}
    </section>
  );
}

export function Row({ k, children }: { k: string; children: ReactNode }) {
  return (
    <div className="row">
      <span className="k">{k}</span>
      <span className="v">{children}</span>
    </div>
  );
}

export function Chip({
  tone = "plain",
  children,
}: {
  tone?: "plain" | "on" | "warn" | "stop" | "ok" | "closed";
  children: ReactNode;
}) {
  return <span className={tone === "plain" ? "chip" : `chip ${tone}`}>{children}</span>;
}

/**
 * A tabular-digit box. One component at two sizes: the pomodoro timer and the
 * seven-day countdown are the same thing, which is why they look the same.
 * `paused` turns the digits amber, which is the whole point of having it.
 */
export function Digit({
  value,
  unit,
  paused,
  large,
}: {
  value: string | number;
  unit: string;
  paused?: boolean;
  large?: boolean;
}) {
  const classes = ["digit", paused ? "paused" : "", large ? "lg" : ""].filter(Boolean).join(" ");
  return (
    <div className={classes}>
      <b>{typeof value === "number" ? String(value).padStart(2, "0") : value}</b>
      <span>{unit}</span>
    </div>
  );
}

export function LogRow({
  at,
  children,
  tamper,
}: {
  at: string;
  children: ReactNode;
  tamper?: boolean;
}) {
  return (
    <div className="log-row">
      <time>{at}</time>
      <p className={tamper ? "tamper" : undefined}>{children}</p>
    </div>
  );
}

export function Empty({ children }: { children: ReactNode }) {
  return <p className="empty">{children}</p>;
}

/**
 * Shown when the service is not running.
 *
 * A desktop app whose backend is a separate process will meet this often, so it
 * is a designed state with the fix in it, not an error dialog.
 */
export function Disconnected({ detail }: { detail?: string }) {
  return (
    <Panel title="Service unreachable" aside={<Chip tone="stop">Offline</Chip>}>
      <p className="prose" style={{ margin: "0 0 12px" }}>
        {detail ?? "Nothing is being enforced and no data can be read while the service is down."}
      </p>
      <p className="prose" style={{ margin: 0, color: "var(--text-3)" }}>
        Start it with:
      </p>
      <pre
        style={{
          margin: "8px 0 0",
          padding: "10px 12px",
          border: "1px solid var(--line-3)",
          background: "var(--bg-0)",
          color: "var(--text-0)",
          fontSize: 11.5,
          overflowX: "auto",
        }}
      >
        dotnet run --project src/FocusTool.Service
      </pre>
    </Panel>
  );
}
