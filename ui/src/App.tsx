/**
 * The window: a sidebar with four places and Settings, the screen you are on, and
 * the layers that can open over any of them (command palette, quick capture, the
 * pre-start confirmation, the end-of-day review).
 *
 * The design's rule: on any given day you see only what you need now, and can
 * reach anything else in one or two clicks or one Ctrl+K.
 */
import { useCallback, useEffect, useState } from "react";
import { finishSession, ServiceError } from "./api";
import { applyAppearance, getPrefs, setPrefs, usePrefs } from "./prefs";
import { NavProvider, ServiceProvider, secondsLeft, useService, useTick, type Dest, type Nav, type StartRequest } from "./service";
import { Icon, ToastProvider, useToast, type IconName } from "./ui";
import { describeList } from "./packs";
import { Palette } from "./overlays/Palette";
import { Capture } from "./overlays/Capture";
import { PreStart } from "./overlays/PreStart";
import { DayReview } from "./overlays/DayReview";
import { Today } from "./screens/Today";
import { Plan } from "./screens/Plan";
import { Focus } from "./screens/Focus";
import { Insights } from "./screens/Insights";
import { Settings } from "./screens/Settings";
import { Onboarding } from "./screens/Onboarding";

export default function App() {
  const prefs = usePrefs();

  useEffect(() => {
    applyAppearance(prefs);
    const media = window.matchMedia?.("(prefers-color-scheme: dark)");
    const onChange = () => applyAppearance(getPrefs());
    media?.addEventListener?.("change", onChange);
    return () => media?.removeEventListener?.("change", onChange);
  }, [prefs]);

  return (
    <ToastProvider>
      <ServiceProvider>
        {prefs.onboarded ? <Shell /> : <Onboarding onDone={() => setPrefs({ onboarded: true })} />}
      </ServiceProvider>
    </ToastProvider>
  );
}

type Layer = null | "palette" | "capture" | "review" | { start: StartRequest };

const PLACES: { dest: Dest; label: string; icon: IconName }[] = [
  { dest: "today", label: "Today", icon: "today" },
  { dest: "plan", label: "Plan", icon: "plan" },
  { dest: "focus", label: "Focus", icon: "focus" },
  { dest: "insights", label: "Insights", icon: "insights" },
];

const ORDER: Dest[] = ["today", "plan", "focus", "insights", "settings"];

export function Shell() {
  const service = useService();
  const toast = useToast();
  const [dest, setDest] = useState<Dest>("today");
  const [tab, setTab] = useState<string | null>(null);
  const [layer, setLayer] = useState<Layer>(null);

  const go = useCallback((next: Dest, nextTab: string | null = null) => {
    setDest(next);
    setTab(nextTab);
    setLayer(null);
    document.querySelector(".main")?.scrollTo?.({ top: 0 });
  }, []);

  const nav: Nav = {
    dest, tab, go,
    openPalette: () => setLayer("palette"),
    openCapture: () => setLayer("capture"),
    startFocus: request => setLayer({ start: request }),
    openReview: () => setLayer("review"),
  };

  // A failed call that a screen let reject still deserves a sentence, not silence.
  useEffect(() => {
    function onRejected(event: PromiseRejectionEvent) {
      const e = event.reason;
      if (!(e instanceof ServiceError)) return;
      event.preventDefault();
      toast(e.detail ? `${e.message} ${e.detail}` : e.message, "error");
    }
    window.addEventListener("unhandledrejection", onRejected);
    return () => window.removeEventListener("unhandledrejection", onRejected);
  }, [toast]);

  useEffect(() => {
    function onKey(e: KeyboardEvent) {
      const ctrl = e.ctrlKey || e.metaKey;
      if (ctrl && e.key.toLowerCase() === "k") {
        e.preventDefault();
        setLayer(l => (l === "palette" ? null : "palette"));
      } else if (ctrl && e.shiftKey && (e.code === "Space" || e.key === " ")) {
        e.preventDefault();
        setLayer("capture");
      } else if (ctrl && !e.shiftKey && !e.altKey && /^[1-5]$/.test(e.key)) {
        e.preventDefault();
        go(ORDER[Number(e.key) - 1]);
      }
    }
    // The desktop shell owns Ctrl+Shift+Space system-wide and raises this event.
    const onCapture = () => setLayer("capture");
    window.addEventListener("keydown", onKey);
    window.addEventListener("follow-through:capture", onCapture);
    return () => {
      window.removeEventListener("keydown", onKey);
      window.removeEventListener("follow-through:capture", onCapture);
    };
  }, [go]);

  const focusing = service.running?.phase === "work";
  useSessionCloser();

  return (
    <NavProvider value={nav}>
      <div className="shell">
        <aside className="sidebar" aria-label="Follow-Through">
          <div className="brand"><span className="brand-mark" aria-hidden="true">✳</span><span className="brand-name">Follow-Through</span></div>
          <button type="button" className="search-trigger" onClick={() => setLayer("palette")} aria-label="Search or do something (Ctrl+K)">
            <Icon name="search" />
            <span className="label-text">Search or do…</span>
            <kbd>Ctrl K</kbd>
          </button>
          <nav aria-label="Main" className="stack-sm" style={{ gap: 2 }}>
            {PLACES.map(p => (
              <button key={p.dest} type="button" className="nav-item" aria-current={dest === p.dest ? "page" : undefined} onClick={() => go(p.dest)}>
                <Icon name={p.icon} />
                <span className="label-text">{p.label}</span>
                {p.dest === "focus" && focusing && <span className="nav-badge">On</span>}
              </button>
            ))}
          </nav>
          <div className="nav-spacer" />
          <button type="button" className="nav-item" onClick={() => setLayer("capture")} aria-label="Capture a thought (Ctrl+Shift+Space)">
            <Icon name="plus" />
            <span className="label-text">Capture a thought</span>
            <kbd>Ctrl ⇧ Space</kbd>
          </button>
          <button type="button" className="nav-item" aria-current={dest === "settings" ? "page" : undefined} onClick={() => go("settings")}>
            <Icon name="settings" />
            <span className="label-text">Settings</span>
          </button>
          <SideStatus />
        </aside>

        <main className="main">
          {service.offline && <OfflineBanner />}
          {dest === "today" ? <Today />
            : dest === "plan" ? <Plan />
            : dest === "focus" ? <Focus />
            : dest === "insights" ? <Insights />
            : <Settings />}
        </main>
      </div>

      {layer === "palette" && <Palette onClose={() => setLayer(null)} />}
      {layer === "capture" && <Capture onClose={() => setLayer(null)} />}
      {layer === "review" && <DayReview onClose={() => setLayer(null)} />}
      {layer && typeof layer === "object" && <PreStart request={layer.start} onClose={() => setLayer(null)} />}
    </NavProvider>
  );
}

/** One quiet line each for blocking, the browsers and what a focus block holds. */
function SideStatus() {
  const { status, offline, focus } = useService();
  const seen = status?.extensions;
  const recent = (iso: string | null | undefined) => !!iso && Date.now() - new Date(iso).getTime() < 10 * 60_000;
  const browsers = [recent(seen?.edgeLastSeenUtc) && "Edge", recent(seen?.chromeLastSeenUtc) && "Chrome"].filter(Boolean);

  return (
    <div className="side-status" aria-live="polite">
      {offline ? (
        <span className="line"><i className="dot warn" />Helper not answering</span>
      ) : (
        <>
          <span className="line">
            <i className={status?.enforcementActive ? "dot on" : "dot"} />
            {status ? (status.enforcementActive ? "Blocking on" : "Blocking off") : "Connecting…"}
          </span>
          {focus?.activeUntilUtc && <span className="line"><i className="dot focus" />Focus list held</span>}
          <span className="line">
            <i className={browsers.length ? "dot on" : "dot warn"} />
            {browsers.length ? `${browsers.join(" and ")} extension connected` : "Browser extension not seen"}
          </span>
          {focus && focus.patterns.length > 0 && <span>{`Focus list: ${describeList(focus.patterns)}`}</span>}
        </>
      )}
    </div>
  );
}

/** Said once, kindly, with what happens meanwhile and what to do. */
function OfflineBanner() {
  const { refresh } = useService();
  const [busy, setBusy] = useState(false);
  return (
    <div className="offline-banner" role="status">
      <span>
        <b>The background helper isn't answering.</b> Your rules stay as they were, and plans and timers
        catch up when it's back. Restarting the computer starts it again.
      </span>
      <span className="spacer" />
      <button type="button" className="btn sm" disabled={busy} onClick={async () => { setBusy(true); await refresh(); setBusy(false); }}>
        {busy ? "Checking…" : "Try again"}
      </button>
    </div>
  );
}

/**
 * Closes a session at the service when its time is up. The mini timer does this
 * too; whichever window gets there first wins, and the other's call is harmless.
 */
function useSessionCloser() {
  const { running, refresh } = useService();
  const toast = useToast();
  const [closed, setClosed] = useState<string | null>(null);
  useTick(1000);

  useEffect(() => {
    if (!running || running.id === closed || secondsLeft(running) > 0) return;
    setClosed(running.id);
    const work = running.phase === "work";
    void finishSession(running.id, "completed").catch(() => undefined).then(() => refresh());
    toast(work ? "Focus block done. Nice work. Time for a short break." : "Break's over. Ready when you are.", "ok");
  });
}
