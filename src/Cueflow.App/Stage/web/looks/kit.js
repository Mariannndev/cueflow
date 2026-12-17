'use strict';
// Materials, drawn once at the start: small seamless pictures (PNG with transparency) which a look lays over its own
// colours, so that metal looks brushed and paper has fibres. In the app they become plain image brushes.

const Kit = (() => {
  // The same picture on every start: a tiny seeded random.
  const seeded = (s) => () => { s = (s + 0x6d2b79f5) | 0; let t = Math.imul(s ^ (s >>> 15), 1 | s); t = (t + Math.imul(t ^ (t >>> 7), 61 | t)) ^ t; return ((t ^ (t >>> 14)) >>> 0) / 4294967296; };
  // Soft noise that repeats without a seam: random values on a grid, smoothly joined.
  function soft(cells, rnd) {
    const v = Float32Array.from({ length: cells * cells }, rnd), at = (x, y) => v[((y % cells) + cells) % cells * cells + ((x % cells) + cells) % cells], ease = (t) => t * t * (3 - 2 * t);
    return (u, w) => {
      const x = u * cells, y = w * cells, i = Math.floor(x), j = Math.floor(y), a = ease(x - i), b = ease(y - j);
      return (at(i, j) * (1 - a) + at(i + 1, j) * a) * (1 - b) + (at(i, j + 1) * (1 - a) + at(i + 1, j + 1) * a) * b;
    };
  }
  // f gives -1..1: below zero darkens, above lightens. `power` is the strongest opacity.
  function tile(size, power, f) {
    const cv = document.createElement('canvas'), g = cv.getContext('2d'), img = g.createImageData((cv.width = size), (cv.height = size));
    for (let y = 0, k = 0; y < size; y++) for (let x = 0; x < size; x++, k += 4) {
      const v = Math.max(-1, Math.min(1, f(x, y, x / size, y / size)));
      img.data[k] = img.data[k + 1] = img.data[k + 2] = v > 0 ? 255 : 0;
      img.data[k + 3] = Math.abs(v) * power * 255;
    }
    g.putImageData(img, 0, 0);
    return `url("${cv.toDataURL()}")`;
  }
  const R = seeded(7), T = Math.PI * 2, rows = (n) => Float32Array.from({ length: n }, () => R() * 2 - 1);
  const tx = {
    // film grain: on anything flat
    grain: () => tile(128, .13, () => R() * 2 - 1),
    // paper and card: cloudy sheet plus short fibres
    paper: () => { const a = soft(5, R), b = soft(22, R), c = soft(64, R); return tile(192, .15, (x, y, u, v) => (a(u, v) - .5) * .3 + (b(u, v) - .5) * .4 + (c(u, v) - .5) * .9 + (R() - .5) * .7); },
    // brushed metal, the strokes run left to right
    metal: () => { const r = rows(192), a = soft(3, R), b = soft(24, R); return tile(192, .17, (x, y, u, v) => r[y] * .75 + (b(u, v) - .5) * .5 + (a(u, v) - .5) * .4 + (R() - .5) * .2); },
    // wood, the grain runs left to right
    wood: () => { const r = rows(256), a = soft(3, R), b = soft(6, R); return tile(256, .34, (x, y, u, v) => { const ring = Math.sin(T * (v * 9 + (a(u, v) - .5) * 2.6 + (b(u, v) - .5) * .7)); return -.28 - Math.pow(Math.abs(ring), 5) * .5 + r[y] * .22 + (R() - .5) * .16; }); },
    // woven cloth of a speaker
    cloth: () => { const p = rows(48), q = rows(48); return tile(96, .34, (x, y) => { const i = x >> 1, j = y >> 1, over = (i + j) % 2; return (over ? .42 + p[i] * .3 : -.5 + q[j] * .3) * ((over ? y : x) % 2 ? 1 : .55); }); },
    // leather: little cells with dark creases
    leather: () => {
      const n = 13, s = 192, pt = Array.from({ length: n * n }, () => [R(), R()]);
      return tile(s, .3, (x, y, u, v) => {
        let a = 9, b = 9;
        const cx = Math.floor(u * n), cy = Math.floor(v * n);
        for (let j = -1; j <= 1; j++) for (let i = -1; i <= 1; i++) {
          const p = pt[((cy + j + n) % n) * n + ((cx + i + n) % n)], d = Math.hypot(cx + i + p[0] - u * n, cy + j + p[1] - v * n);
          if (d < a) { b = a; a = d; } else if (d < b) b = d;
        }
        const crease = b - a;
        return crease < .13 ? -1 + crease * 4 : .34 - a * .5;
      });
    },
    // plaster, concrete, cast plastic
    plaster: () => { const a = soft(4, R), b = soft(11, R), c = soft(40, R); return tile(192, .16, (x, y, u, v) => (a(u, v) - .5) * .4 + (b(u, v) - .5) * .5 + (c(u, v) - .5) * .7 + (R() - .5) * .35); },
    // dust and hair scratches on glass, plastic and records
    dust: () => {
      const spots = new Map();
      for (let i = 0; i < 34; i++) { let x = R() * 256, y = R() * 256, a = R() * T; const len = R() < .3 ? 20 + R() * 34 : 1; for (let k = 0; k < len; k++) { spots.set((Math.floor(y + 256) % 256) * 256 + Math.floor(x + 256) % 256, .25 + R() * .5); x += Math.cos(a); y += Math.sin(a); a += (R() - .5) * .16; } }
      return tile(256, .3, (x, y) => spots.get(y * 256 + x) || 0);
    },
  };
  const root = document.documentElement.style;
  for (const [name, make] of Object.entries(tx)) root.setProperty(`--tx-${name}`, make());
  return { names: Object.keys(tx) };
})();
