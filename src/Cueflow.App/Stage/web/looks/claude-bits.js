'use strict';
// The small helpers Claude's look files share, as they stand at the top of looks/claude/s2-carousel.js in the gallery.
globalThis.claudeBits = (() => {
  const near = (k) => Math.max(0, 1 - k), ease = (t) => t * t * (3 - 2 * t);
  return {
    near, ease, TAU: Math.PI * 2,
    step: (off, first, rest) => Math.sign(off) * (first * Math.min(1, Math.abs(off)) + rest * Math.max(0, Math.abs(off) - 1)),
    rnd: (i, n = 1) => { const x = Math.sin(i * 127.1 + n * 311.7) * 43758.5453; return x - Math.floor(x); },
    make: (html) => { const t = document.createElement('template'); t.innerHTML = html.trim(); return t.content.firstElementChild; },
    put: (box, ...html) => { for (const h of html) box.append(claudeBits.make(h)); },
    mid: (env) => clamp(Math.round(env.P), 0, env.n - 1),
    // The title and the artist written somewhere on the scene; `f` gets the track when another one comes to the middle.
    says(env, f) { const i = claudeBits.mid(env); if (i !== env.said) { env.said = i; f(env.items[i], i); } },
  };
})();
