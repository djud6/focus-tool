import { useEffect, useState } from "react";
import { getStatus, ServiceError, setBlocking, type Status } from "./api";
import { Chrome, type Screen } from "./Chrome";
import { Disconnected } from "./components";
import { Now } from "./screens/Now";
import { Lock } from "./screens/Lock";
import { Rules } from "./screens/Rules";
import { Timer } from "./screens/Timer";
import { Calendar } from "./screens/Calendar";
import { Insight } from "./screens/Insight";
import { Breaks } from "./screens/Breaks";
import { Plan } from "./screens/Plan";

export default function App() {
  const [status, setStatus] = useState<Status | null>(null);
  const [offline, setOffline] = useState<string | null>(null);
  const [screen, setScreen] = useState<Screen>("now");
  const [editingPattern, setEditingPattern] = useState("");
  const [failure, setFailure] = useState<string | null>(null);

  // Screens let a failed call reject without catching it. Rather than a button
  // that silently does nothing, every such failure lands in one bar at the top.
  useEffect(() => {
    function onRejected(event: PromiseRejectionEvent) {
      const e = event.reason;
      if (!(e instanceof ServiceError)) return;
      event.preventDefault();
      setFailure(e.detail ? `${e.message} ${e.detail}` : e.message);
    }
    window.addEventListener("unhandledrejection", onRejected);
    return () => window.removeEventListener("unhandledrejection", onRejected);
  }, []);

  async function toggleBlocking(on: boolean) {
    try {
      await setBlocking(on);
      setStatus(await getStatus());
    } catch (e) {
      setFailure(e instanceof ServiceError ? e.message : "Blocking could not be switched.");
    }
  }

  useEffect(() => {
    let cancelled = false;

    async function poll() {
      try {
        const s = await getStatus();
        if (cancelled) return;
        setStatus(s);
        setOffline(null);
      } catch (e) {
        if (cancelled) return;
        setStatus(null);
        setOffline(e instanceof ServiceError ? e.message : "The service could not be reached.");
      }
    }

    void poll();
    const timer = setInterval(() => void poll(), 5000);
    return () => {
      cancelled = true;
      clearInterval(timer);
    };
  }, []);

  return (
    <div style={{ minHeight: "100%", display: "flex", flexDirection: "column" }}>
      <Chrome status={status} screen={screen} onNavigate={next => { setEditingPattern(""); setScreen(next); }}
        onToggleBlocking={on => void toggleBlocking(on)} />
      {failure &&
        <div role="alert" className="failure-bar">
          <span>{failure}</span>
          <button type="button" onClick={() => setFailure(null)}>Dismiss</button>
        </div>}
      <main className="page">
        {offline ? (
          <Disconnected detail={offline} />
        ) : screen === "now" ? (
          <Now onTakeBreak={() => setScreen("breaks")} onPlan={() => setScreen("plan")} />
        ) : screen === "plan" ? (
          <Plan />
        ) : (screen === "rules" || screen === "new rule") ? (
          <Rules key={`${screen}:${editingPattern}`} editorOnly={screen === "new rule"} initialPattern={editingPattern}
            onEdit={pattern => { setEditingPattern(pattern); setScreen("new rule"); }} />
        ) : screen === "timer" ? (
          <Timer blockingOn={status?.enforcementActive ?? null} />
        ) : screen === "calendar" ? (
          <Calendar />
        ) : screen === "breaks" ? (
          <Breaks />
        ) : screen === "insight" ? (
          <Insight />
        ) : (
          <Lock onManageBreaks={() => setScreen("breaks")} />
        )}
      </main>
    </div>
  );
}
