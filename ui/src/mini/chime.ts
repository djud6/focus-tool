// A short rising three-note chime, synthesised so there is no audio file to ship.
// Browsers keep audio suspended until a click, so the start buttons call unlock().
let context: AudioContext | null = null;

function audio(): AudioContext | null {
  try {
    context ??= new AudioContext();
    if (context.state === "suspended") void context.resume();
    return context;
  } catch {
    return null;
  }
}

export function chime() {
  const ctx = audio();
  if (!ctx) return;

  [523.25, 659.25, 783.99, 1046.5].forEach((frequency, i) => {
    const at = ctx.currentTime + i * 0.12;
    const osc = ctx.createOscillator();
    const gain = ctx.createGain();
    osc.type = "triangle";
    osc.frequency.value = frequency;
    gain.gain.setValueAtTime(0.0001, at);
    gain.gain.exponentialRampToValueAtTime(0.25, at + 0.02);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + 0.5);
    osc.connect(gain).connect(ctx.destination);
    osc.start(at);
    osc.stop(at + 0.55);
  });
}

chime.unlock = () => void audio();
