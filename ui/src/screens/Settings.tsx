/**
 * SETTINGS: the things set once and rarely touched. Advanced controls live here,
 * one level down, so the everyday screens stay calm.
 */
import { useEffect, useState } from "react";
import { invoke, isTauri } from "@tauri-apps/api/core";
import {
  clearAiKey, getAiStatus, getBreaks, saveBreakSettings, setAiKey,
  type AiIntakeStatus, type AiProvider, type BreakStatus,
} from "../api";
import { setPrefs, usePrefs, type Theme } from "../prefs";
import { useNav, useService } from "../service";
import { Pill, Toggle, problem, useToast, whenLocal } from "../ui";

export function Settings() {
  const nav = useNav();

  useEffect(() => {
    if (nav.tab) document.getElementById(`settings-${nav.tab}`)?.scrollIntoView({ block: "start" });
  }, [nav.tab]);

  return (
    <div className="page narrow">
      <header>
        <h1 className="page-title">Settings</h1>
        <p className="page-sub">Set once, change any time.</p>
      </header>
      <Timers />
      <BreakSettings />
      <Reminders />
      <Startup />
      <Appearance />
      <AiReading />
      <Uninstall />
    </div>
  );
}

function Section({ id, title, children }: { id: string; title: string; children: React.ReactNode }) {
  return (
    <section id={`settings-${id}`} className="card" aria-labelledby={`settings-${id}-title`}>
      <h2 id={`settings-${id}-title`} className="section-title" style={{ marginBottom: 4 }}>{title}</h2>
      {children}
    </section>
  );
}

function Timers() {
  const prefs = usePrefs();
  return (
    <Section id="timers" title="Your day">
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Focus block length</p><p className="setting-desc">New plans use this. Breaks are 5 minutes after 25, 10 after 50.</p></div>
        <div className="segmented" role="group" aria-label="Focus block length">
          {([25, 50] as const).map(m => <button key={m} type="button" aria-pressed={prefs.focusMinutes === m} onClick={() => setPrefs({ focusMinutes: m })}>{`${m} min`}</button>)}
        </div>
      </div>
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Day starts and ends</p><p className="setting-desc">Plans stay inside these hours.</p></div>
        <input className="input time" type="time" aria-label="Day starts" value={prefs.dayStart} onChange={e => setPrefs({ dayStart: e.target.value })} />
        <input className="input time" type="time" aria-label="Day ends" value={prefs.dayEnd} onChange={e => setPrefs({ dayEnd: e.target.value })} />
      </div>
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Lunch</p><p className="setting-desc">A break the planner keeps free.</p></div>
        <input className="input time" type="time" aria-label="Lunch at" disabled={!prefs.lunch} value={prefs.lunchStart} onChange={e => setPrefs({ lunchStart: e.target.value })} />
        <Toggle checked={prefs.lunch} label="Plan a lunch break" onChange={lunch => setPrefs({ lunch })} />
      </div>
    </Section>
  );
}

const waitWords = (w: number | null) => (w === null ? "next morning" : w === 0 ? "none" : `${w} min`);

function BreakSettings() {
  const toast = useToast();
  const [status, setStatus] = useState<BreakStatus | null>(null);
  const [length, setLength] = useState<number | null>(null);
  const [busy, setBusy] = useState(false);

  const load = () => void getBreaks().then(s => { setStatus(s); setLength(s.settings.lengthMinutes); }).catch(() => setStatus(null));
  useEffect(load, []);

  async function save() {
    if (!status || length === null) return;
    setBusy(true);
    try {
      const result = await saveBreakSettings({ lengthMinutes: length, waitMinutes: status.settings.waitMinutes });
      toast(result.outcome === "applied" ? "Break length saved." : `Longer breaks start ${whenLocal(result.effectiveAtLocal)}.`, result.outcome === "applied" ? "ok" : "attention");
      load();
    } catch (e) {
      toast(problem(e, "Break settings couldn't be saved."), "error");
    } finally {
      setBusy(false);
    }
  }

  return (
    <Section id="breaks" title="Breaks">
      {!status ? <p className="muted">Break settings appear when the background helper is running.</p> : (
        <>
          <div className="setting">
            <div className="setting-text"><p className="setting-title">Break length</p><p className="setting-desc">Shorter applies right away; longer waits until the next morning.</p></div>
            <input className="input num" type="number" min={5} max={240} aria-label="Break length in minutes" value={length ?? ""} onChange={e => setLength(Number(e.target.value))} />
            <span className="muted small">min</span>
            <button type="button" className="btn sm" disabled={busy || length === status.settings.lengthMinutes || !length || length < 5 || length > 240} onClick={() => void save()}>Save</button>
          </div>
          <div className="setting">
            <div className="setting-text">
              <p className="setting-title">Wait before an unplanned break</p>
              <p className="setting-desc">{`Grows with breaks taken in the last seven days: ${status.settings.waitMinutes.map(waitWords).join(", ")}. Planned breaks never wait.`}</p>
            </div>
          </div>
          {status.pendingSettings && (
            <p className="note">{`Waiting to apply ${whenLocal(status.pendingSettingsEffectiveAtLocal)}: ${status.pendingSettings.lengthMinutes}-minute breaks.`}</p>
          )}
        </>
      )}
    </Section>
  );
}

function Reminders() {
  const prefs = usePrefs();
  return (
    <Section id="reminders" title="Reminders and the mini timer">
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Remind me before a focus block</p><p className="setting-desc">Five minutes before, and once if it's started late. Never more.</p></div>
        <Toggle checked={prefs.reminders} label="Remind me before a focus block" onChange={reminders => setPrefs({ reminders })} />
      </div>
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Chime</p><p className="setting-desc">A soft sound when a block or break ends.</p></div>
        <Toggle checked={prefs.chime} label="Chime" onChange={chime => setPrefs({ chime })} />
      </div>
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Mini timer</p><p className="setting-desc">A small dino in the corner of the screen that says what's next and starts it in one click.</p></div>
        <Toggle checked={prefs.miniTimer} label="Show the mini timer" onChange={miniTimer => {
          setPrefs({ miniTimer });
          if (isTauri()) void invoke("set_mini_visible", { visible: miniTimer });
        }} />
      </div>
    </Section>
  );
}

/** Starting with Windows: the app opens minimised at login, mini timer in the corner. */
function Startup() {
  const toast = useToast();
  const [on, setOn] = useState<boolean | null>(null);

  useEffect(() => {
    if (isTauri()) void invoke<boolean>("get_autostart").then(setOn).catch(() => setOn(null));
  }, []);

  async function change(next: boolean) {
    try {
      setOn(await invoke<boolean>("set_autostart", { enabled: next }));
      toast(next ? "Follow-Through will start when you sign in." : "Follow-Through won't start on its own.", "ok");
    } catch (e) {
      toast(problem(e, "Windows didn't accept that change."), "error");
    }
  }

  return (
    <Section id="startup" title="Windows">
      <div className="setting">
        <div className="setting-text">
          <p className="setting-title">Start with Windows</p>
          <p className="setting-desc">Opens minimised when you sign in, with the mini timer in the corner. Blocking runs either way; this is just the app.</p>
        </div>
        {on === null
          ? <span className="note">{isTauri() ? "Checking…" : "In the desktop app"}</span>
          : <Toggle checked={on} label="Start with Windows" onChange={next => void change(next)} />}
      </div>
      <div className="setting">
        <div className="setting-text">
          <p className="setting-title">Quick capture from anywhere</p>
          <p className="setting-desc">Ctrl+Shift+Space opens capture even while you're in another app, unless another program already uses those keys.</p>
        </div>
      </div>
    </Section>
  );
}

function Appearance() {
  const prefs = usePrefs();
  return (
    <Section id="appearance" title="Appearance">
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Theme</p></div>
        <div className="segmented" role="group" aria-label="Theme">
          {(["system", "light", "dark"] as Theme[]).map(t => (
            <button key={t} type="button" aria-pressed={prefs.theme === t} onClick={() => setPrefs({ theme: t })}>{t === "system" ? "Match Windows" : t[0].toUpperCase() + t.slice(1)}</button>
          ))}
        </div>
      </div>
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Reduce motion</p><p className="setting-desc">Turns off animations, including the dino's. Windows' own setting is respected too.</p></div>
        <Toggle checked={prefs.reduceMotion} label="Reduce motion" onChange={reduceMotion => setPrefs({ reduceMotion })} />
      </div>
    </Section>
  );
}

const PROVIDERS: { id: AiProvider; name: string; hint: string; prefix: string; keyUrl: string }[] = [
  { id: "groq", name: "Groq", hint: "Free tier with rate limits. PDFs are read as text on this computer first.", prefix: "gsk_", keyUrl: "console.groq.com/keys" },
  { id: "anthropic", name: "Claude", hint: "Paid. Reads PDFs directly, including tables and scanned pages.", prefix: "sk-ant-", keyUrl: "console.anthropic.com" },
];

function AiReading() {
  const toast = useToast();
  const [status, setStatus] = useState<AiIntakeStatus | null>(null);
  const [provider, setProvider] = useState<AiProvider>("groq");
  const [key, setKey] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => { void getAiStatus().then(s => { setStatus(s); if (s.provider) setProvider(s.provider as AiProvider); }).catch(() => setStatus(null)); }, []);

  const chosen = PROVIDERS.find(p => p.id === provider)!;
  const looksRight = key.trim().startsWith(chosen.prefix);

  async function save() {
    setBusy(true);
    setError(null);
    try {
      setStatus(await setAiKey(provider, key.trim()));
      setKey("");
      toast(`AI reading is on, using ${chosen.name}.`, "ok");
    } catch (e) {
      setError(problem(e, "That key couldn't be saved."));
    } finally {
      setBusy(false);
    }
  }

  async function remove() {
    setBusy(true);
    try {
      await clearAiKey();
      setStatus(await getAiStatus());
      toast("AI reading is off. Brain dumps are read line by line.", "ok");
    } catch (e) {
      toast(problem(e, "The key couldn't be removed."), "error");
    } finally {
      setBusy(false);
    }
  }

  return (
    <Section id="ai" title="AI reading">
      <p className="muted small" style={{ marginBottom: 8 }}>
        Turns a rambling brain dump into tasks with estimates, and reads timetable PDFs. It only reads; you review everything before it's saved.
        Without it, each line becomes a task.
      </p>
      {status?.configured ? (
        <div className="setting">
          <div className="setting-text">
            <p className="setting-title">On <Pill tone="accent">{PROVIDERS.find(p => p.id === status.provider)?.name ?? status.provider ?? "AI"}</Pill></p>
            <p className="setting-desc">{status.model ? `Model: ${status.model}. ` : ""}The key is stored encrypted on this computer and never shown again.</p>
          </div>
          <button type="button" className="btn sm" disabled={busy} onClick={() => void remove()}>Turn off</button>
        </div>
      ) : (
        <div className="stack-sm">
          <div className="segmented" role="group" aria-label="Provider">
            {PROVIDERS.map(p => <button key={p.id} type="button" aria-pressed={provider === p.id} onClick={() => setProvider(p.id)}>{p.name}</button>)}
          </div>
          <p className="note">{`${chosen.hint} Get a key at ${chosen.keyUrl}.`}</p>
          <div className="row nowrap">
            <input className="input" type="password" autoComplete="off" aria-label={`${chosen.name} API key`} placeholder={`${chosen.prefix}…`} value={key} onChange={e => setKey(e.target.value)} />
            <button type="button" className="btn primary" disabled={busy || !looksRight} onClick={() => void save()}>{busy ? "Saving…" : "Turn on"}</button>
          </div>
          {key && !looksRight && <p className="note">{`${chosen.name} keys start with ${chosen.prefix}`}</p>}
          {status === null && <p className="note">AI reading settings appear when the background helper is running.</p>}
          {error && <p className="error-text" role="alert">{error}</p>}
        </div>
      )}
    </Section>
  );
}

function Uninstall() {
  const { status } = useService();
  const prefs = usePrefs();
  return (
    <Section id="uninstall" title="Leaving, and starting over">
      <div className="setting">
        <div className="setting-text">
          <p className="setting-title">Uninstall</p>
          <p className="setting-desc">Windows Settings › Apps › Installed apps › Follow-Through. It removes the background helper and puts your browsers back as they were. Nothing waits.</p>
        </div>
        {isTauri() && <button type="button" className="btn sm" onClick={() => void invoke("open_apps_settings").catch(() => undefined)}>Open Apps</button>}
      </div>
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Commitment mode</p><p className="setting-desc">An optional promise that makes uninstalling wait a day. Coming in a later version.</p></div>
        <Pill>Later</Pill>
      </div>
      <div className="setting">
        <div className="setting-text"><p className="setting-title">Show the welcome again</p><p className="setting-desc">Walk through setup from the start. Nothing is reset.</p></div>
        <button type="button" className="btn sm" disabled={!prefs.onboarded} onClick={() => setPrefs({ onboarded: false })}>Show</button>
      </div>
      <p className="note" style={{ marginTop: 8 }}>{`Follow-Through${status ? ` · helper ${status.serviceVersion}` : ""} · Study Buddy is on the way.`}</p>
    </Section>
  );
}
