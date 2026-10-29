/**
 * The small set of parts every screen is built from: icons, toggles, checks,
 * modals, tabs and toasts. One of each, so a toggle on Settings and a toggle on
 * Focus are the same toggle.
 */
import { createContext, useCallback, useContext, useEffect, useRef, useState, type ReactNode } from "react";
import { ServiceError } from "./api";

/* Icons: stroke drawings at 24px, coloured by currentColor. */

const PATHS = {
  today: "M12 3v2M12 19v2M5.6 5.6l1.4 1.4M17 17l1.4 1.4M3 12h2M19 12h2M5.6 18.4 7 17M17 7l1.4-1.4M12 8a4 4 0 1 0 0 8 4 4 0 0 0 0-8z",
  plan: "M4 6h16v14H4zM4 10h16M8 3v4M16 3v4",
  focus: "M12 3 5 6v5c0 4.4 3 8.4 7 10 4-1.6 7-5.6 7-10V6z",
  insights: "M5 20V11M12 20V5M19 20v-6",
  settings: "M12 9a3 3 0 1 0 0 6 3 3 0 0 0 0-6zM19.4 15a1.6 1.6 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.6 1.6 0 0 0-2.7 1.1V21a2 2 0 1 1-4 0v-.1a1.6 1.6 0 0 0-2.7-1.1l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1A1.6 1.6 0 0 0 3.6 15H3a2 2 0 1 1 0-4h.1a1.6 1.6 0 0 0 1.1-2.7l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1A1.6 1.6 0 0 0 9.7 4.6V3a2 2 0 1 1 4 0v.1a1.6 1.6 0 0 0 2.7 1.1l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.6 1.6 0 0 0-.3 1.8 1.6 1.6 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.6 1.6 0 0 0-1.5 1z",
  search: "M11 4a7 7 0 1 0 0 14 7 7 0 0 0 0-14zM20 20l-4-4",
  plus: "M12 5v14M5 12h14",
  check: "M5 12.5 10 17 19 7",
  play: "M8 5v14l11-7z",
  close: "M6 6l12 12M18 6 6 18",
  up: "M12 19V5M6 11l6-6 6 6",
  down: "M12 5v14M6 13l6 6 6-6",
  file: "M14 3H6v18h12V7zM14 3v4h4",
  sparkle: "M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8z",
  clock: "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM12 7v5l3 2",
  coffee: "M4 9h13v5a5 5 0 0 1-5 5H9a5 5 0 0 1-5-5zM17 10h1.5a2.5 2.5 0 0 1 0 5H17M8 3v3M12 3v3",
  globe: "M12 3a9 9 0 1 0 0 18 9 9 0 0 0 0-18zM3 12h18M12 3c2.5 2.6 3.6 5.6 3.6 9s-1.1 6.4-3.6 9c-2.5-2.6-3.6-5.6-3.6-9S9.5 5.6 12 3z",
  edit: "M4 20h4L19 9l-4-4L4 16zM14 6l4 4",
  trash: "M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3",
  arrow: "M5 12h14M13 6l6 6-6 6",
  external: "M14 4h6v6M20 4l-9 9M18 14v6H4V6h6",
} as const;

export type IconName = keyof typeof PATHS;

export function Icon({ name, size = 18 }: { name: IconName; size?: number }) {
  return (
    <svg width={size} height={size} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.8"
      strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
      <path d={PATHS[name]} />
    </svg>
  );
}

export function Toggle({ checked, onChange, label, tone, disabled }: {
  checked: boolean; onChange: (next: boolean) => void; label: string; tone?: "focus"; disabled?: boolean;
}) {
  return (
    <button type="button" role="switch" aria-checked={checked} aria-label={label} disabled={disabled}
      className={tone === "focus" ? "toggle focus" : "toggle"} onClick={() => onChange(!checked)} />
  );
}

export function Check({ checked, onChange, label }: { checked: boolean; onChange: () => void; label: string }) {
  return (
    <button type="button" role="checkbox" aria-checked={checked} aria-label={label} className="check" onClick={onChange}>
      <Icon name="check" size={12} />
    </button>
  );
}

export function Pill({ tone, children }: { tone?: "accent" | "focus" | "attention" | "danger"; children: ReactNode }) {
  return <span className={tone ? `pill ${tone}` : "pill"}>{children}</span>;
}

export function Tabs<T extends string>({ value, onChange, tabs, label }: {
  value: T; onChange: (next: T) => void; label: string;
  tabs: { id: T; label: string; count?: number }[];
}) {
  return (
    <div role="tablist" aria-label={label} className="tabs">
      {tabs.map(t => (
        <button key={t.id} type="button" role="tab" aria-selected={value === t.id} onClick={() => onChange(t.id)}>
          {t.label}{t.count ? <span className="count">{t.count}</span> : null}
        </button>
      ))}
    </div>
  );
}

/**
 * A dialog. Escape and the scrim both close it, focus moves into it on open and
 * back to where it was on close, and Tab stays inside while it is open.
 */
export function Modal({ label, onClose, children, wide }: {
  label: string; onClose: () => void; children: ReactNode; wide?: boolean;
}) {
  const box = useRef<HTMLDivElement>(null);

  useEffect(() => {
    const previous = document.activeElement as HTMLElement | null;
    const first = box.current?.querySelector<HTMLElement>("[autofocus], input, textarea, select, button");
    first?.focus();
    return () => previous?.focus?.();
  }, []);

  function onKeyDown(e: React.KeyboardEvent) {
    if (e.key === "Escape") {
      e.stopPropagation();
      onClose();
      return;
    }
    if (e.key !== "Tab" || !box.current) return;
    const focusable = [...box.current.querySelectorAll<HTMLElement>("button:not(:disabled), input, textarea, select, [tabindex]")];
    if (focusable.length === 0) return;
    const first = focusable[0], last = focusable[focusable.length - 1];
    if (e.shiftKey && document.activeElement === first) { e.preventDefault(); last.focus(); }
    else if (!e.shiftKey && document.activeElement === last) { e.preventDefault(); first.focus(); }
  }

  return (
    <div className="scrim center" onMouseDown={e => { if (e.target === e.currentTarget) onClose(); }} onKeyDown={onKeyDown}>
      <div ref={box} role="dialog" aria-modal="true" aria-label={label} className={wide ? "modal wide" : "modal"}>
        {children}
      </div>
    </div>
  );
}

/* Toasts: every action says what happened, once, and gets out of the way. */

export type ToastTone = "ok" | "focus" | "attention" | "error";
type Toast = { id: number; text: string; tone: ToastTone; action?: { label: string; run: () => void } };

const ToastContext = createContext<(text: string, tone?: ToastTone, action?: Toast["action"]) => void>(() => undefined);

export function ToastProvider({ children }: { children: ReactNode }) {
  const [toasts, setToasts] = useState<Toast[]>([]);
  const next = useRef(1);

  const show = useCallback((text: string, tone: ToastTone = "ok", action?: Toast["action"]) => {
    const id = next.current++;
    setToasts(current => [...current.slice(-2), { id, text, tone, action }]);
    window.setTimeout(() => setToasts(current => current.filter(t => t.id !== id)), action ? 7000 : 4500);
  }, []);

  return (
    <ToastContext.Provider value={show}>
      {children}
      <div className="toast-stack" role="status" aria-live="polite">
        {toasts.map(t => (
          <div key={t.id} className={`toast ${t.tone}`}>
            <span className="toast-icon" aria-hidden="true">{t.tone === "error" ? "!" : t.tone === "attention" ? "i" : "✓"}</span>
            <span>{t.text}</span>
            {t.action && (
              <button type="button" className="btn quiet sm" onClick={() => { t.action!.run(); setToasts(c => c.filter(x => x.id !== t.id)); }}>
                {t.action.label}
              </button>
            )}
            <button type="button" className="btn icon" aria-label="Dismiss" onClick={() => setToasts(c => c.filter(x => x.id !== t.id))}>
              <Icon name="close" size={14} />
            </button>
          </div>
        ))}
      </div>
    </ToastContext.Provider>
  );
}

export const useToast = () => useContext(ToastContext);

/** A failure, in words a person can act on. */
export function problem(e: unknown, fallback: string): string {
  if (e instanceof ServiceError) return e.detail ? `${e.message} ${e.detail}` : e.message;
  return e instanceof Error && e.message ? e.message : fallback;
}

/* Formatting */

const pad = (n: number) => String(n).padStart(2, "0");

/** 95 -> "1h 35m"; 40 -> "40m". */
export function duration(minutes: number): string {
  const m = Math.max(0, Math.round(minutes));
  if (m < 60) return `${m}m`;
  return m % 60 ? `${Math.floor(m / 60)}h ${m % 60}m` : `${Math.floor(m / 60)}h`;
}

/** Seconds as mm:ss, or h:mm:ss past the hour. */
export function countdown(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  const h = Math.floor(s / 3600);
  return h ? `${h}:${pad(Math.floor((s % 3600) / 60))}:${pad(s % 60)}` : `${pad(Math.floor(s / 60))}:${pad(s % 60)}`;
}

/** A Date's local HH:mm. */
export function hhmm(date: Date): string {
  return `${pad(date.getHours())}:${pad(date.getMinutes())}`;
}

/** Minutes after midnight as HH:mm. */
export function clockOf(minutes: number): string {
  const m = ((Math.round(minutes) % 1440) + 1440) % 1440;
  return `${pad(Math.floor(m / 60))}:${pad(m % 60)}`;
}

/** "2026-10-29T06:00:00" -> "tomorrow at 06:00", "Fri at 06:00" or a date. */
export function whenLocal(value: string | null | undefined, now = new Date()): string {
  if (!value) return "tomorrow at 06:00";
  const d = new Date(value);
  if (Number.isNaN(d.getTime())) return value;
  const days = Math.round((startOfDay(d) - startOfDay(now)) / 86_400_000);
  const time = hhmm(d);
  if (days === 0) return `today at ${time}`;
  if (days === 1) return `tomorrow at ${time}`;
  if (days > 1 && days < 7) return `${d.toLocaleDateString(undefined, { weekday: "long" })} at ${time}`;
  return `${d.toLocaleDateString(undefined, { day: "numeric", month: "short" })} at ${time}`;
}

function startOfDay(d: Date) {
  return new Date(d.getFullYear(), d.getMonth(), d.getDate()).getTime();
}

/** "Wednesday 28 October". */
export function longDate(d = new Date()): string {
  return d.toLocaleDateString(undefined, { weekday: "long", day: "numeric", month: "long" });
}

export function greeting(d = new Date()): string {
  const h = d.getHours();
  return h < 5 ? "Still up" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening";
}
