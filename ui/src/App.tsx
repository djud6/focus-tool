import { useEffect, useState } from "react";
import { getStatus, ServiceError, type Status } from "./api";
import { Chrome, type Screen } from "./Chrome";
import { Disconnected } from "./components";
import { Now } from "./screens/Now";
import { Lock } from "./screens/Lock";
import { Rules } from "./screens/Rules";
import { Timer } from "./screens/Timer";
import { Calendar } from "./screens/Calendar";
import { Insight } from "./screens/Insight";
import { Breaks } from "./screens/Breaks";

export default function App() {
  const [status, setStatus] = useState<Status | null>(null);
  const [offline, setOffline] = useState<string | null>(null);
  const [screen, setScreen] = useState<Screen>("now");
  const [editingPattern, setEditingPattern] = useState("");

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
      <Chrome status={status} screen={screen} onNavigate={next => { setEditingPattern(""); setScreen(next); }} />
      <main className="page">
        {offline ? (
          <Disconnected detail={offline} />
        ) : screen === "now" ? (
          <Now onTakeBreak={() => setScreen("breaks")} />
        ) : (screen === "rules" || screen === "new rule") ? (
          <Rules key={`${screen}:${editingPattern}`} editorOnly={screen === "new rule"} initialPattern={editingPattern}
            onEdit={pattern => { setEditingPattern(pattern); setScreen("new rule"); }} />
        ) : screen === "timer" ? (
          <Timer />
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
