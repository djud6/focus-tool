/**
 * First run, in four short steps: hello, the browsers, what a focus block blocks,
 * and a first plan. Transparent about every system change, and every step can be
 * skipped; nothing here is a gate.
 */
import { useState } from "react";
import { setFocusList } from "../api";
import { Dino } from "../mini/Dino";
import { PACKS, entriesOf } from "../packs";
import { setPrefs } from "../prefs";
import { useService } from "../service";
import { Icon, Pill, problem, useToast } from "../ui";
import { PlanMyDay } from "./Plan";
import { NavProvider, type Nav } from "../service";

export function Onboarding({ onDone }: { onDone: () => void }) {
  const [step, setStep] = useState(0);
  const next = () => setStep(s => s + 1);

  return (
    <div className="onboard">
      <div className="onboard-inner" style={step === 3 ? { width: "min(1000px, 100%)" } : undefined}>
        <div className="onboard-progress" aria-hidden="true">{[0, 1, 2, 3].map(i => <i key={i} data-on={i <= step} />)}</div>
        <p className="stat-label">{`Step ${step + 1} of 4 · ${["Welcome", "Your browsers", "Your focus list", "Your first plan"][step]}`}</p>
        {step === 0 ? <Welcome onNext={next} />
          : step === 1 ? <BrowsersStep onNext={next} />
          : step === 2 ? <FocusListStep onNext={next} />
          : <FirstPlan onDone={onDone} />}
        {step < 3 && <button type="button" className="btn quiet" style={{ justifySelf: "start" }} onClick={onDone}>Skip setup</button>}
      </div>
    </div>
  );
}

function Welcome({ onNext }: { onNext: () => void }) {
  const { status, offline } = useService();
  return (
    <>
      <section className="hero plan onboard-card">
        <h1 className="hero-title">Meet your new starting buddy.</h1>
        <p className="hero-sub">Follow-Through helps you make realistic plans, start tasks, and protect your attention. You stay in control of what it does.</p>
        <div className="hero-actions"><button type="button" className="btn primary lg" autoFocus onClick={onNext}>Get started <Icon name="arrow" size={14} /></button></div>
        <div className="hero-dino"><Dino /></div>
      </section>
      <p className="note">
        {offline ? "The background helper isn't running yet. Setup can continue; blocking starts once it's running."
          : status ? `The background helper is running. Blocking is ${status.enforcementActive ? "on" : "off for now; you turn it on in Focus"}.`
          : "Checking the background helper…"}
        {" "}It only blocks what you choose, and the adult-content line.
      </p>
    </>
  );
}

function BrowsersStep({ onNext }: { onNext: () => void }) {
  const { status } = useService();
  const recent = (iso: string | null | undefined) => !!iso && Date.now() - new Date(iso).getTime() < 10 * 60_000;
  const edge = recent(status?.extensions?.edgeLastSeenUtc), chrome = recent(status?.extensions?.chromeLastSeenUtc);
  return (
    <section className="card stack">
      <div>
        <h1 className="section-title">Let blocking work in your browsers</h1>
        <p className="muted" style={{ marginTop: 4 }}>A small extension shows a calm page instead of a blocked site, and can tame YouTube. Edge and Chrome are supported.</p>
      </div>
      {[["Microsoft Edge", edge], ["Google Chrome", chrome]].map(([name, ok]) => (
        <div key={String(name)} className="browser-card">
          <Icon name="globe" size={22} /><span className="name" style={{ flex: 1 }}>{name}</span>
          <Pill tone={ok ? "accent" : undefined}>{ok ? "Connected" : "Waiting"}</Pill>
        </div>
      ))}
      <ol className="steps-list">
        <li>Open <code>edge://extensions</code> or <code>chrome://extensions</code>.</li>
        <li>Turn on <b>Developer mode</b>, choose <b>Load unpacked</b>.</li>
        <li>Pick <code>C:\Program Files\Follow-Through\extension</code>. This page notices within a minute.</li>
      </ol>
      <p className="note">Firefox and other browsers are closed while blocking is on, since they can't be managed the same way.</p>
      <div className="row"><button type="button" className="btn primary" onClick={onNext}>{edge || chrome ? "Continue" : "I'll do this later"}</button></div>
    </section>
  );
}

function FocusListStep({ onNext }: { onNext: () => void }) {
  const { focus, refresh } = useService();
  const toast = useToast();
  const [picked, setPicked] = useState<string[]>(["social", "video"]);
  const [busy, setBusy] = useState(false);

  async function save() {
    setBusy(true);
    try {
      const entries = PACKS.filter(p => picked.includes(p.id)).flatMap(entriesOf);
      await setFocusList([...new Set([...(focus?.patterns ?? []), ...entries])]);
      await refresh();
      onNext();
    } catch (e) {
      toast(problem(e, "That couldn't be saved. You can choose later in Focus."), "attention");
      onNext();
    } finally {
      setBusy(false);
    }
  }

  return (
    <section className="card stack">
      <div>
        <h1 className="section-title">What pulls you away?</h1>
        <p className="muted" style={{ marginTop: 4 }}>These get blocked while a focus block runs, and only then. You can change this any time.</p>
      </div>
      <div className="packs">
        {PACKS.map(p => {
          const on = picked.includes(p.id);
          return (
            <button key={p.id} type="button" className="pack" data-on={on} aria-pressed={on} onClick={() => setPicked(ps => (on ? ps.filter(x => x !== p.id) : [...ps, p.id]))}>
              <span className="pack-head">{p.name}<span className="tick" aria-hidden="true">{on && <Icon name="check" size={12} />}</span></span>
              <span className="pack-desc">{p.description}</span>
            </button>
          );
        })}
      </div>
      <div className="row"><button type="button" className="btn primary" disabled={busy} onClick={() => void save()}>{picked.length ? "Use these" : "Continue without"}</button></div>
    </section>
  );
}

/** The real "Plan my day", hosted here with navigation that simply finishes setup. */
function FirstPlan({ onDone }: { onDone: () => void }) {
  const finish = () => { setPrefs({ onboarded: true }); onDone(); };
  const nav: Nav = {
    dest: "plan", tab: "day", go: () => finish(), openPalette: () => undefined, openCapture: () => undefined,
    startFocus: () => finish(), openReview: () => undefined,
  };
  return (
    <section className="stack">
      <h1 className="section-title">Let's make a plan that actually fits.</h1>
      <NavProvider value={nav}><PlanMyDay /></NavProvider>
      <button type="button" className="btn" style={{ justifySelf: "start" }} onClick={finish}>Skip, take me to Today</button>
    </section>
  );
}
