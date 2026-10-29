import "./dino.css";

/**
 * The mini timer's dinosaur. One drawing; the state on the parent decides what it
 * does: bobs while idle, runs while working, naps on a break, jumps when done.
 */
export function Dino() {
  return (
    <svg className="dino" viewBox="0 0 170 120" role="img" aria-hidden="true">
      <g className="ground">
        <line x1="4" y1="106" x2="166" y2="106" />
      </g>
      <g className="zzz">
        <text x="120" y="22">z</text>
        <text x="132" y="12">z</text>
        <text x="142" y="4">Z</text>
      </g>
      <g className="confetti">
        <rect x="20" y="0" width="6" height="10" rx="2" fill="#FF5E8A" />
        <rect x="52" y="0" width="6" height="10" rx="2" fill="#3DD6FF" />
        <rect x="88" y="0" width="6" height="10" rx="2" fill="#FFE14D" />
        <rect x="124" y="0" width="6" height="10" rx="2" fill="#8C6BFF" />
        <rect x="148" y="0" width="6" height="10" rx="2" fill="#5BE37D" />
      </g>
      <g className="body">
        {/* tail */}
        <path d="M44 72 Q18 76 6 60 Q24 68 46 60 Z" fill="#4CC25E" />
        {/* back spikes */}
        <path d="M40 58 l6 -11 l6 9 Z M52 51 l6 -12 l6 10 Z M64 48 l6 -12 l6 11 Z M77 47 l6 -11 l5 11 Z" fill="#FF9F43" />
        {/* back leg */}
        <g className="leg leg-back">
          <rect x="50" y="78" width="12" height="22" rx="5" fill="#3FAE52" />
          <rect x="48" y="96" width="17" height="7" rx="3.5" fill="#3FAE52" />
        </g>
        {/* torso and belly */}
        <ellipse cx="66" cy="68" rx="30" ry="21" fill="#5BD16B" />
        <ellipse cx="72" cy="74" rx="19" ry="11" fill="#D4F7B5" />
        {/* front leg */}
        <g className="leg leg-front">
          <rect x="70" y="80" width="12" height="20" rx="5" fill="#5BD16B" />
          <rect x="68" y="96" width="17" height="7" rx="3.5" fill="#5BD16B" />
        </g>
        {/* neck and head */}
        <path d="M78 60 Q84 44 92 40 L104 52 Q94 64 88 72 Z" fill="#5BD16B" />
        <rect x="86" y="20" width="48" height="34" rx="16" fill="#5BD16B" />
        <circle cx="122" cy="44" r="4.5" fill="#FF8FA3" opacity=".8" />
        <circle cx="128" cy="30" r="1.6" fill="#2E8A41" />
        {/* eye: open, and closed for a nap */}
        <g className="eye-open">
          <circle cx="110" cy="32" r="7.5" fill="#fff" />
          <circle className="pupil" cx="112" cy="33" r="4" fill="#1D2433" />
          <circle cx="113.5" cy="31" r="1.4" fill="#fff" />
        </g>
        <path className="eye-closed" d="M104 33 Q110 38 116 33" stroke="#1D2433" strokeWidth="2.5" fill="none" strokeLinecap="round" />
        <path className="mouth" d="M108 46 Q118 52 128 46" stroke="#1D2433" strokeWidth="2.5" fill="none" strokeLinecap="round" />
        {/* arm, which waves when done */}
        <path className="arm" d="M90 66 q9 1 11 -6" stroke="#3FAE52" strokeWidth="5" fill="none" strokeLinecap="round" />
      </g>
    </svg>
  );
}
