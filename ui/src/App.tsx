import { useEffect, useState } from "react";
import { getStatus, ServiceError, type Status } from "./api";
import { Chrome, type Screen } from "./Chrome";
import { Disconnected } from "./components";
import { Now } from "./screens/Now";
import { Lock } from "./screens/Lock";
import { Rules } from "./screens/Rules";

export default function App() {
  const [status, setStatus] = useState<Status | null>(null);
  const [offline, setOffline] = useState<string | null>(null);
  const [screen, setScreen] = useState<Screen>("now");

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
      <Chrome status={status} screen={screen} onNavigate={setScreen} />
      <main className="page">
        {offline ? (
          <Disconnected detail={offline} />
        ) : screen === "now" ? (
          <Now />
        ) : screen === "rules" ? (
          <Rules />
        ) : screen === "lock" ? (
          <Lock status={status} />
        ) : (
          <NotBuilt screen={screen} />
        )}
      </main>
    </div>
  );
}

function NotBuilt({ screen }: { screen: Screen }) {
  return (
    <section className="panel">
      <header>
        <span className="label">{screen}</span>
        <span className="chip">Next</span>
      </header>
      <div className="body">
        <p className="prose" style={{ margin: 0 }}>
          Not built yet. Now, Rules and Lock come first because they carry the behaviour that
          the design could not express on its own.
        </p>
      </div>
    </section>
  );
}
