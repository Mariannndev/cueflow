'use strict';
// Second version of the scenes for music, after real visualisers.
Object.assign(globalThis.claudeBits, {
  // What does not move is painted once; `key` says when it has to be painted again.
  still(st, name, key, w, h, k, paint) {
    const s = (st.pics ||= {}), c = s[name] ||= { cv: el('canvas') };
    if (c.key !== key) { c.key = key; c.cv.width = w * k; c.cv.height = h * k; const g = c.cv.getContext('2d'); g.scale(k, k); paint(g); }
    return c.cv;
  },
  glow(g, x, y, r, from, to = from.replace(/[\d.]+\)$/, '0)')) { const f = g.createRadialGradient(x, y, 0, x, y, r); f.addColorStop(0, from); f.addColorStop(1, to); return f; },
  line(g, x0, y0, x1, y1, ...stops) { const f = g.createLinearGradient(x0, y0, x1, y1); stops.forEach((s, i) => f.addColorStop(i / (stops.length - 1), s)); return f; },
  // Dark corners and a little film grain, the last thing on every painted ground.
  finish(g, w, h, dark = .6) {
    const v = g.createRadialGradient(w / 2, h * .45, h * .35, w / 2, h * .45, w * .64); v.addColorStop(0, 'rgba(0,0,0,0)'); v.addColorStop(1, `rgba(0,0,0,${dark})`); g.fillStyle = v; g.fillRect(0, 0, w, h);
    for (let i = 0; i < 2600; i++) { g.fillStyle = i % 2 ? 'rgba(255,255,255,.035)' : 'rgba(0,0,0,.07)'; g.fillRect(claudeBits.rnd(i, 21) * w, claudeBits.rnd(i, 22) * h, 1.3, 1.3); }
  },
  // A closed soft line through points [x0, y0, x1, y1…].
  ring(g, p) {
    const n = p.length / 2; g.beginPath(); g.moveTo((p[0] + p[2 * n - 2]) / 2, (p[1] + p[2 * n - 1]) / 2);
    for (let i = 0; i < n; i++) { const j = (i + 1) % n; g.quadraticCurveTo(p[2 * i], p[2 * i + 1], (p[2 * i] + p[2 * j]) / 2, (p[2 * i + 1] + p[2 * j + 1]) / 2); }
    g.closePath(); return g;
  },
});

(() => {
  const { still, glow, line, finish, ring, rnd, TAU } = claudeBits;
  const add = (look) => Looks.add('claude', 'music', look);
  const pc = (v) => v / 100, calm = () => reduced.matches, song = () => (typeof Gallery === 'undefined' ? null : Gallery.state);
  // A quiet guess of what sounded before we began to look, so that a scene with a memory does not start empty.
  const guess = (i, b) => { const beat = Math.exp(-(i % 30) / 7), q = b / 31; return clamp((q < .25 ? beat * .85 : .12) + (.32 + .3 * Math.sin(i * .021 + b * .4)) * Math.max(0, Math.sin(b * .62 + Math.floor(i / 60) * 1.7)) * (1.05 - q * .5) + rnd(i, b) * .1, 0, 1); };

  // 1. The song draws its own round print: each moment leaves a ray of dots, a full turn is the whole song.
  add({
    name: 'Відбиток пісні', from: ['MusicDNA', 'https://github.com/harjot-oberai/MusicDNA'],
    defs: { size: ['Крапки', 40, 200, 5, 100, '%'], echo: ['Тінь відбитка', 0, 100, 5, 60, '%'] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent, cover }) {
      const cx = cover.x, cy = cover.y, N = 216, K = 13, s = song(), at = s && s.dur ? s.pos / s.dur : t / 90 % 1;
      g.drawImage(still(st, 'bg', accent, w, h, 1, (c) => {
        c.fillStyle = '#0c0b12'; c.fillRect(0, 0, w, h); c.fillStyle = glow(c, cx - 120, cy - 130, 560, hue(0, .34, -14)); c.fillRect(0, 0, w, h);
        c.lineWidth = 1; for (let r = 118; r < 620; r += 9) { c.strokeStyle = `rgba(255,255,255,${r < 244 ? .075 : .03})`; c.beginPath(); c.arc(cx, cy, r, 0, TAU); c.stroke(); }
        for (let i = 0; i < 120; i++) { const q = i / 120 * TAU, b = i % 10 === 0; c.strokeStyle = `rgba(255,255,255,${b ? .6 : .26})`; c.lineWidth = b ? 1.6 : 1; c.beginPath(); c.moveTo(cx + Math.cos(q) * 246, cy + Math.sin(q) * 246); c.lineTo(cx + Math.cos(q) * (b ? 256 : 251), cy + Math.sin(q) * (b ? 256 : 251)); c.stroke(); }
        finish(c, w, h);
      }), 0, 0, w, h);
      const pr = (st.pr ||= el('canvas')), slot = Math.floor(at * N), key = `${accent}|${v.size}|${s?.index ?? 0}`;
      const dots = (i, get) => {
        const c = st.pc, q = (i + .5) / N * TAU - Math.PI / 2;
        for (let j = 0; j < K; j++) {
          const val = get(j), r = 122 + j * 9.2, R = (.6 + val * 4.6) * pc(v.size) * (.72 + j / K * .4);
          c.fillStyle = hue(j * 9 - 46, .3 + val * .7, 6 + val * 22); c.beginPath(); c.arc(260 + Math.cos(q) * r, 260 + Math.sin(q) * r, R, 0, TAU); c.fill();
          if (val > .5) { c.fillStyle = 'rgba(255,255,255,.75)'; c.beginPath(); c.arc(260 + Math.cos(q) * r - R * .3, 260 + Math.sin(q) * r - R * .3, R * .28, 0, TAU); c.fill(); }
        }
      };
      if (st.key !== key || slot < st.slot - 1) { // a new song: what was played before we looked is filled in from a quiet guess
        st.key = key; pr.width = pr.height = 1040; st.pc = pr.getContext('2d'); st.pc.scale(2, 2);
        for (let i = 0; i < slot; i++) dots(i, (j) => clamp((.25 + .5 * Math.sin(i * .19 + j * .5) ** 2) * (.5 + .9 * rnd(i, j)) * (i % 8 === 0 ? 1.4 : .85) * (1.1 - j / K * .5), 0, 1));
        st.slot = slot; st.sum = new Float32Array(K); st.n = 0;
      }
      for (let j = 0; j < K; j++) st.sum[j] = Math.max(st.sum[j] * .985, clamp(a.bands[Math.round(j * 2.35)] * 1.3, 0, 1));
      while (st.slot < slot) { dots(st.slot, (j) => st.sum[j]); st.slot++; st.sum.fill(0); }
      if (v.echo) { const z = 2.35 + a.bass * .12; g.save(); g.globalAlpha = pc(v.echo) * (.2 + a.level * .22); g.translate(cx, cy); g.rotate(calm() ? 0 : t * -.03); g.scale(z, z); g.drawImage(pr, -260, -260, 520, 520); g.restore(); }
      g.save(); g.translate(cx, cy); const z = 1 + (calm() ? 0 : a.pulse * .018); g.scale(z, z); g.drawImage(pr, -260, -260, 520, 520);
      // the pen: the ray that is being written now
      g.rotate(at * TAU - Math.PI / 2);
      g.strokeStyle = line(g, 112, 0, 250, 0, 'rgba(255,255,255,0)', 'rgba(255,255,255,.9)', 'rgba(255,255,255,0)'); g.lineWidth = 1.4; g.beginPath(); g.moveTo(112, 0); g.lineTo(250, 0); g.stroke();
      for (let j = 0; j < K; j++) { const q = clamp(a.bands[Math.round(j * 2.35)] * 1.3, 0, 1), x = 122 + j * 9.2; g.fillStyle = glow(g, x, 0, 5 + q * 17, hue(j * 9 - 46, .25 + q * .6, 24)); g.fillRect(x - 22, -22, 44, 44); g.fillStyle = '#fff'; g.beginPath(); g.arc(x, 0, 1.2 + q * 3.4, 0, TAU); g.fill(); }
      g.restore();
    },
  });

  // 2. Ridges of sound, one behind another, running away to the horizon.
  add({
    name: 'Хребти', from: ['catnip', 'https://github.com/noriah/catnip'],
    defs: { high: ['Висота', 30, 200, 5, 100, '%'], rows: ['Рядів', 12, 34, 1, 24], speed: ['Швидкість', 40, 200, 10, 100, '%'] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent }) {
      const M = 49, hz = h * .37, R = (st.rows ||= Array.from({ length: 40 }, (_, r) => Float32Array.from({ length: M }, (_, i) => guess(r * 5, Math.floor(Math.abs(i - 24) * 1.1)) * .7)));
      g.drawImage(still(st, 'sky', accent, w, h, 1, (c) => {
        c.fillStyle = line(c, 0, 0, 0, hz + 60, '#05060f', hue(-30, 1, -38), hue(0, 1, -14), hue(22, 1, 8)); c.fillRect(0, 0, w, h);
        for (let i = 0; i < 130; i++) { c.fillStyle = `rgba(255,255,255,${.2 + rnd(i, 3) * .7})`; c.beginPath(); c.arc(rnd(i, 1) * w, rnd(i, 2) ** 1.6 * hz * .9, .4 + rnd(i, 4) * 1.1, 0, TAU); c.fill(); }
        c.fillStyle = glow(c, w / 2, hz + 20, 420, 'rgba(255,236,205,.75)'); c.fillRect(0, 0, w, h);
      }), 0, 0, w, h);
      st.f = (st.f || 0) + dt * 11 * pc(v.speed) * (calm() ? 0 : 1);
      while (st.f >= 1) { st.f--; const r = R.pop(); for (let i = 0; i < M; i++) { const m = Math.abs(i - 24) / 24, b = m * 26, k = Math.floor(b); r[i] = lerp(a.bands[k], a.bands[Math.min(31, k + 1)], b - k) * (1.05 - m * .3); } for (let z = 0; z < 2; z++) { let was = r[0]; for (let i = 1; i < M - 1; i++) { const me = r[i]; r[i] = (was + me * 2 + r[i + 1]) / 4; was = me; } } R.unshift(r); }
      const n = v.rows;
      for (let r = n; r >= 0; r--) { // the far ones first
        const d = (r + st.f) / n, p = Math.max(0, 1 - d) ** 2.3, y = hz + 6 + p * (h - hz + 50), half = lerp(w * .46, w * .95, p), H = lerp(44, 330, p) * pc(v.high), row = R[r];
        g.beginPath(); g.moveTo(w / 2 - half - 40, y + 260);
        const X = (i) => w / 2 + (i / (M - 1) * 2 - 1) * half, Y = (i) => { const q = row[i]; return y - (q * q * .5 + q * .5) * H; }; g.lineTo(X(0), Y(0)); for (let i = 1; i < M - 1; i++) g.quadraticCurveTo(X(i), Y(i), (X(i) + X(i + 1)) / 2, (Y(i) + Y(i + 1)) / 2); g.lineTo(X(M - 1), Y(M - 1));
        g.lineTo(w / 2 + half + 40, y + 260); g.closePath();
        g.fillStyle = line(g, 0, y - H * .9, 0, y + 26 + p * 40, hue(18 - d * 40, 1, -2 - d * 2), hue(-12 - d * 26, 1, -40 + d * 22), `rgba(6,5,14,1)`); g.fill();
        g.lineWidth = .8 + p * 2; g.strokeStyle = `rgba(255,244,226,${(.3 + p * .65).toFixed(2)})`; g.stroke();
        if (r % 3 === 0 && d > .3) { g.fillStyle = `rgba(255,220,190,${(.05 * d).toFixed(3)})`; g.fillRect(0, hz - 20, w, y - hz + 60); } // haze between the rows
      }
      g.fillStyle = line(g, 0, h * .72, 0, h, 'rgba(5,4,12,0)', 'rgba(5,4,12,.85)'); g.fillRect(0, h * .72, w, h * .28);
    },
  });

  // 3. A soft shape round the cover, with late coloured echoes of itself.
  add({
    name: 'Кольорові луни', from: ['Trap Nation', 'https://www.youtube.com/user/AllTrapNation'],
    defs: { swing: ['Розмах', 30, 200, 5, 100, '%'], late: ['Запізнення', 1, 9, 1, 4], dust: ['Порошинки', 0, 160, 10, 90] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent, cover }) {
      const N = 64, cx = cover.x, cy = cover.y, L = (st.log ||= Array.from({ length: 64 }, () => new Float32Array(N))), now = (st.now ||= new Float32Array(N));
      g.drawImage(still(st, 'bg', accent, w, h, 1, (c) => { c.fillStyle = '#08080d'; c.fillRect(0, 0, w, h); c.fillStyle = glow(c, cx, cy, 640, hue(8, .5, -20)); c.fillRect(0, 0, w, h); finish(c, w, h, .7); }), 0, 0, w, h);
      // dust that flies at you out of the middle
      st.d ||= Array.from({ length: 160 }, (_, i) => [rnd(i, 1) * TAU, rnd(i, 2), .5 + rnd(i, 3)]);
      for (let i = 0; i < v.dust; i++) { const p = st.d[i]; if (!calm()) p[1] += dt * (.06 + a.bass * .5 + a.pulse * .25) * p[2] * (.2 + p[1]); if (p[1] > 1) { p[1] = .12; p[0] = Math.random() * TAU; } const r = p[1] * 600, s = .5 + p[1] * 3.2 * p[2]; g.fillStyle = `rgba(255,255,255,${(Math.min(1, p[1] * 3 - .3) * .62).toFixed(2)})`; g.beginPath(); g.arc(cx + Math.cos(p[0]) * r, cy + Math.sin(p[0]) * r * .8, s, 0, TAU); g.fill(); }
      for (let i = 0; i < N; i++) { const m = Math.abs((i / N * 2 + 1) % 2 - 1) * 22, k = Math.floor(m), q = clamp(lerp(a.bands[k], a.bands[k + 1], m - k) * 1.35 - .08, 0, 1); now[i] += (q ** 1.5 - now[i]) * Math.min(1, dt * (q > now[i] ? 26 : 9)); }
      st.k = (st.k || 0) + dt * 60; while (st.k >= 1) { st.k--; const r = L.pop(); r.set(now); L.unshift(r); }
      const jx = calm() ? 0 : Math.sin(t * 31) * a.bass ** 3 * 5, jy = calm() ? 0 : Math.cos(t * 27) * a.bass ** 3 * 5, P = (st.P ||= new Float32Array(N * 2));
      const shape = (row, k, grow) => { for (let i = 0; i < N; i++) { const l = row[(i + N - 1) % N], m = row[i], n = row[(i + 1) % N], r = (136 + a.bass * 12) * grow + (l + m * 2 + n) / 4 * 118 * pc(v.swing) * k, q = i / N * TAU + Math.PI / 2; P[i * 2] = cx + jx + Math.cos(q) * r; P[i * 2 + 1] = cy + jy + Math.sin(q) * r; } return ring(g, P); };
      const tint = [[-92, -14], [-62, -10], [-32, -8], [-6, -6], [18, -6], [40, -4], [62, 0]];
      for (let e = 6; e >= 0; e--) { shape(L[Math.min(63, (e + 1) * v.late)], 1 + e * .13, 1 + e * .02); g.fillStyle = hue(tint[e][0], .95, tint[e][1]); g.fill(); }
      shape(now, 1, 1); g.fillStyle = line(g, cx - 120, cy - 170, cx + 100, cy + 190, '#fff', '#f3eef6', '#cdc3d6'); g.fill();
      g.strokeStyle = 'rgba(255,255,255,.95)'; g.lineWidth = 2; g.stroke();
      g.fillStyle = glow(g, cx, cy + 12, 158, 'rgba(20,8,24,.75)'); g.beginPath(); g.arc(cx, cy + 12, 158, 0, TAU); g.save(); shape(now, 1, 1); g.clip(); g.fillRect(cx - 160, cy - 150, 320, 330); g.restore();
    },
  });

  // 4. One line bent by a formula: roses, knots and spirals turn into each other and leave a trail.
  const FORM = [
    (u, a) => { const r = .62 + .36 * Math.cos(u * 5); return [Math.cos(u) * r * 1.5, Math.sin(u) * r]; },
    (u) => [Math.sin(u * 3) * 1.45, Math.sin(u * 2 + .6) * .95],
    (u) => { const r = .55 + .42 * Math.cos(u * 1.5); return [Math.cos(u * 2.5) * r * 1.6, Math.sin(u * 2.5) * r]; },
    (u) => { const r = (1 - Math.abs(u / Math.PI - 1)) ** .8; return [Math.cos(u * 6) * r * 1.65, Math.sin(u * 6) * r]; },
    (u) => [Math.cos(u) * 1.15 + Math.cos(u * 7) * .34, Math.sin(u) * .7 - Math.sin(u * 7) * .28],
    (u) => [Math.sin(u) * 1.6, Math.sin(u * 2) * .78 + Math.cos(u * 9) * .12],
  ];
  add({
    name: 'Суперскоп', from: ['Winamp AVS', 'https://en.wikipedia.org/wiki/Advanced_Visualization_Studio'],
    defs: { trail: ['Слід', 60, 97, 1, 90, '%'], bend: ['Вигин від звуку', 0, 200, 5, 100, '%'], hold: ['Секунд на фігуру', 3, 16, 1, 6] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent, cover }) {
      const W = 640, H = 360, A = (st.A ||= Object.assign(el('canvas'), { width: W, height: H })), B = (st.B ||= Object.assign(el('canvas'), { width: W, height: H })), c = B.getContext('2d');
      st.n = (st.n || 0) + dt / v.hold; if (a.beat) st.n += .03; st.r = (st.r || 0) + dt * (.12 + a.mid * .5);
      // the trail: the last picture a little larger, turned and dimmer
      c.globalCompositeOperation = 'source-over'; c.globalAlpha = 1; c.fillStyle = '#05060c'; c.fillRect(0, 0, W, H);
      if (!calm()) { c.save(); c.globalAlpha = pc(v.trail) ** (dt * 60); c.translate(W / 2, H * cover.y / h); c.rotate(.006 + a.bass * .012); const z = 1.012 + a.bass * .022; c.scale(z, z); c.drawImage(A, -W / 2, -H * cover.y / h); c.restore(); }
      const f = Math.floor(st.n), m = claudeBits.ease(clamp((st.n - f) * 3 - 2, 0, 1)), F = FORM[f % FORM.length], G = FORM[(f + 1) % FORM.length], T = 420, sx = 168 * (1 + a.pulse * .07), sy = 148 * (1 + a.pulse * .07), cs = Math.cos(Math.sin(st.r) * .5), sn = Math.sin(Math.sin(st.r) * .5);
      const bright = new Path2D(); c.lineCap = 'round'; c.lineJoin = 'round';
      for (let s = 0; s < 6; s++) { // six lengths of the line, each in its own colour
        c.beginPath();
        for (let i = 0; i <= T / 6; i++) {
          const k = (s * T / 6 + i) / T, u = k * TAU, p = F(u), q = G(u), b = a.bands[Math.floor(Math.abs(k * 2 - 1) * 28)] * pc(v.bend), n = 1 + b * .34 * Math.sin(u * 34 + t * 9);
          let x = lerp(p[0], q[0], m) * n, y = lerp(p[1], q[1], m) * n; const X = x * cs - y * sn * .7, Y = x * sn * .7 + y * cs;
          const ex = W / 2 + X * sx, ey = H * cover.y / h + Y * sy; c.lineTo(ex, ey); bright.lineTo(ex, ey);
        }
        c.strokeStyle = hue(s * 34 - 85, .95, -6 + a.pulse * 10); c.lineWidth = 3.5 + a.level * 5; c.stroke();
      }
      g.drawImage(B, 0, 0, w, h); st.A = B; st.B = A;
      g.save(); g.scale(w / W, h / H); g.lineCap = g.lineJoin = 'round'; g.lineWidth = 1.1 + a.pulse * .8; g.strokeStyle = `rgba(255,255,255,${(.7 + a.pulse * .3).toFixed(2)})`; g.stroke(bright); g.restore();
      g.drawImage(still(st, 'gl', 1, w, h, .5, (q) => { q.fillStyle = line(q, 0, 0, w * .7, h, 'rgba(255,255,255,.1)', 'rgba(255,255,255,0)', 'rgba(0,0,0,.3)'); q.fillRect(0, 0, w, h); finish(q, w, h, .7); }), 0, 0, w, h);
    },
  });

  // 5. Sound painted in time: a row of brushes on the right, the paint runs away to the left.
  add({
    name: 'Спектрограма', from: ['Chrome Music Lab', 'https://musiclab.chromeexperiments.com/Spectrogram/'],
    defs: { speed: ['Швидкість', 40, 260, 10, 120, '%'], heat: ['Жар', 50, 200, 5, 105, '%'] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent, cover }) {
      const W = 480, H = 270, X = 452, A = (st.A ||= Object.assign(el('canvas'), { width: W, height: H })), c = A.getContext('2d'), mid = Math.round(H * cover.y / h);
      const paint = (c, x, s, get) => { for (let i = 0; i < 64; i++) { const b = i / 2, k = Math.floor(b), q = clamp(lerp(get(k), get(Math.min(31, k + 1)), b - k) * pc(v.heat) * 1.3 - .05, 0, 1); if (q < .03) continue; c.fillStyle = st.ramp[Math.round(q * 32)]; const y0 = i / 64, u = mid * y0, d = (H - mid) * y0; c.fillRect(x, mid - u - mid / 64, s, mid / 64 + .6); c.fillRect(x, mid + d, s, (H - mid) / 64 + .6); } };
      if (st.key !== accent) { st.key = accent; st.ramp = Array.from({ length: 33 }, (_, i) => { const q = i / 32; return q < .34 ? hue(-100 + q * 90, q * 2.4, -34 + q * 40) : q < .72 ? hue(-69 + (q - .34) * 180, 1, -20 + (q - .34) * 34) : hue(lerp(4, 58, (q - .72) / .28), 1, lerp(-6, 26, (q - .72) / .28)); }); c.fillStyle = '#07070d'; c.fillRect(0, 0, W, H); for (let x = 0; x < X; x += 2) paint(c, x, 2, (b) => guess(x / 2, b) * (b < 8 ? .5 : .72)); }
      st.f = (st.f || 0) + dt * 60 * pc(v.speed) * (calm() ? 0 : 1); const s = Math.min(8, Math.floor(st.f)); st.f -= s;
      if (s) { // the sheet moves, fresh paint goes on at the brushes; low notes in the middle, high ones at both edges
        c.globalCompositeOperation = 'copy'; c.drawImage(A, -s, 0); c.globalCompositeOperation = 'source-over'; c.fillStyle = '#07070d'; c.fillRect(X - s, 0, W, H);
        paint(c, X - s, s, (b) => a.bands[b]);
      }
      g.imageSmoothingEnabled = true; g.drawImage(A, 0, 0, w, h);
      g.fillStyle = line(g, 0, 0, w, 0, 'rgba(7,7,13,.92)', 'rgba(7,7,13,.35)', 'rgba(7,7,13,0)', 'rgba(7,7,13,0)'); g.fillRect(0, 0, w, h); // the past cools down
      const ox = -(((st.o = (st.o || 0) + s * 2)) % 96);
      g.strokeStyle = 'rgba(255,255,255,.11)'; g.lineWidth = 1; g.beginPath(); for (let x = X * 2 + ox; x > 0; x -= 96) { g.moveTo(x, 0); g.lineTo(x, h); } for (let i = 1; i < 5; i++) { g.moveTo(0, cover.y - i * cover.y / 5); g.lineTo(X * 2, cover.y - i * cover.y / 5); g.moveTo(0, cover.y + i * (h - cover.y) / 5); g.lineTo(X * 2, cover.y + i * (h - cover.y) / 5); } g.stroke();
      // the rail that carries the brushes
      const rx = X * 2; g.fillStyle = line(g, rx, 0, w, 0, '#0b0b11', '#3a3b46', '#17181f', '#0c0c12'); g.fillRect(rx, 0, w - rx, h); g.fillStyle = 'rgba(255,255,255,.4)'; g.fillRect(rx, 0, 1.2, h);
      for (let i = 0; i < 16; i++) for (const d of [-1, 1]) {
        const q = clamp(a.bands[i * 2] * 1.25 * pc(v.heat), 0, 1), y = cover.y + d * (i + .5) / 16 * (d < 0 ? cover.y : h - cover.y);
        if (q > .08) { g.fillStyle = glow(g, rx, y, 10 + q * 44, st.ramp[Math.round(q * 32)].replace(/[\d.]+\)$/, `${(q * .75).toFixed(2)})`)); g.fillRect(rx - 54, y - 54, 108, 108); }
        g.fillStyle = '#6c6f7d'; g.fillRect(rx + 8, y - 4, w - rx - 18, 8); g.fillStyle = 'rgba(255,255,255,.4)'; g.fillRect(rx + 8, y - 4, w - rx - 18, 1.4);
        g.fillStyle = st.ramp[Math.round(q * 32)]; g.beginPath(); g.moveTo(rx - 5 - q * 5, y); g.lineTo(rx + 10, y - 6); g.lineTo(rx + 10, y + 6); g.fill();
      }
    },
  });

  // 6. Two walls of lights meet behind the cover; the peaks hang a moment and fall.
  add({
    name: 'Світлодіодна стіна', from: ['audioMotion', 'https://github.com/hvianna/audioMotion-analyzer'],
    defs: { cols: ['Стовпців', 8, 20, 1, 14], rows: ['Поділок', 8, 22, 1, 15], fall: ['Падіння піків', 20, 200, 10, 80, '%'] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent, cover }) {
      const C = v.cols, R = v.rows, pk = (st.pk ||= new Float32Array(20)), lv = (st.lv ||= new Float32Array(20)), fl = h * .78;
      // a wall is seen at an angle: `u` 0 at the edge of the screen, 1 at the cover
      const X = (u) => (u * 1.75 / (1 + u * .75)) * w * .47, K = (u) => 1 - .62 * (u * 1.75 / (1 + u * .75)), top = (u) => fl - fl * .97 * K(u);
      const cell = (c, i, r, side, f = 1) => { const u0 = (i + .1) / C, u1 = (i + .9) / C, x0 = X(u0), x1 = X(u1), y = (u, q) => fl + (f > 0 ? top(u) - fl : (fl - top(u)) * .5) * q, q0 = (r + .12) / R, q1 = (r + .86) / R, s = (x) => side ? w - x : x; c.beginPath(); c.moveTo(s(x0), y(u0, q0)); c.lineTo(s(x1), y(u1, q0)); c.lineTo(s(x1), y(u1, q1)); c.lineTo(s(x0), y(u0, q1)); c.closePath(); };
      const col = (r, o, l = 0) => { const q = r / R; return q > .8 ? `rgba(255,${70 + l * 4},${60 + l * 4},${o})` : hue(q * 60 - 20, o, l + q * 10); };
      g.drawImage(still(st, 'off', `${accent}|${C}|${R}`, w, h, 1.4, (c) => {
        c.fillStyle = '#07070b'; c.fillRect(0, 0, w, h); c.fillStyle = line(c, 0, fl, 0, h, '#17171f', '#060609'); c.fillRect(0, fl, w, h - fl);
        for (const side of [0, 1]) { c.fillStyle = line(c, side ? w : 0, 0, w / 2, 0, '#23232d', '#0c0c11'); c.beginPath(); const s = (x) => side ? w - x : x; c.moveTo(s(0), fl + 4); c.lineTo(s(X(1)), fl + 2); c.lineTo(s(X(1)), top(1) - 4); c.lineTo(s(0), top(0) - 8); c.fill(); c.strokeStyle = 'rgba(255,255,255,.3)'; c.lineWidth = 1.2; c.stroke();
          for (let i = 0; i < C; i++) for (let r = 0; r < R; r++) { cell(c, i, r, side); c.fillStyle = col(r, .13, -8); c.fill(); c.strokeStyle = 'rgba(0,0,0,.7)'; c.lineWidth = 1; c.stroke(); } }
        finish(c, w, h, .45);
      }), 0, 0, w, h);
      g.fillStyle = glow(g, w / 2, fl - 70, 330, hue(0, .16 + a.pulse * .36, 6)); g.fillRect(150, 0, w - 300, h);
      for (let i = 0; i < C; i++) {
        const q = clamp(a.bands[Math.round((1 - i / (C - 1)) * 29)] * 1.22, 0, 1); lv[i] += (q - lv[i]) * Math.min(1, dt * (q > lv[i] ? 34 : 10)); pk[i] = Math.max(lv[i], pk[i] - dt * .42 * pc(v.fall));
        const n = Math.round(lv[i] * R), p = Math.min(R - 1, Math.round(pk[i] * R));
        for (const side of [0, 1]) {
          for (let r = 0; r < n; r++) { cell(g, i, r, side); g.fillStyle = col(r, 1, -8); g.fill(); if (r < 7) { cell(g, i, r, side, -1); g.fillStyle = col(r, .24 - r * .032, 0); g.fill(); } }
          if (n) { const x0 = X((i + .5) / C), y = top((i + .5) / C), yy = fl + (y - fl) * (n - .5) / R, s = 46 * K((i + .5) / C); g.fillStyle = glow(g, side ? w - x0 : x0, yy, s, col(n - 1, .42, 16)); g.fillRect((side ? w - x0 : x0) - s, yy - s, s * 2, s * 2); }
          if (p > 0) { cell(g, i, p, side); g.fillStyle = '#fff'; g.fill(); }
        }
      }
    },
  });

  // 7. A net over the whole screen; a beat bends it like a lens and the wave runs out to the edges.
  add({
    name: 'Жива сітка', from: ['Party Mode', 'https://github.com/preziotte/party-mode'],
    defs: { power: ['Сила удару', 20, 220, 10, 100, '%'], stiff: ['Пружність', 40, 200, 10, 100, '%'], lens: ['Лінза', 0, 200, 10, 100, '%'] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent, cover }) {
      const C = 33, R = 20, n = C * R, gx = (w + 80) / (C - 1), gy = (h + 80) / (R - 1);
      if (!st.x) { st.x = new Float32Array(n); st.y = new Float32Array(n); st.u = new Float32Array(n); st.v = new Float32Array(n); st.hits = []; }
      const { x, y, u, v: s } = st, d = Math.min(dt, .033);
      g.drawImage(still(st, 'bg', accent, w, h, 1, (c) => { c.fillStyle = '#080910'; c.fillRect(0, 0, w, h); c.fillStyle = glow(c, w * .24, -20, 620, hue(-20, .4, -14)); c.fillRect(0, 0, w, h); c.fillStyle = glow(c, w * .86, h * 1.05, 520, hue(34, .36, -16)); c.fillRect(0, 0, w, h); finish(c, w, h); }), 0, 0, w, h);
      if (a.beat && !calm()) { st.k = (st.k || 0) + 1; const q = st.k * 2.4; st.hits.push([cover.x + Math.cos(q) * (170 + (st.k % 3) * 90), cover.y + Math.sin(q) * 150, 0]); if (st.hits.length > 4) st.hits.shift(); }
      for (const p of st.hits) p[2] += d;
      const K = 95 * pc(v.stiff), L = 420;
      for (let r = 0; r < R; r++) for (let c = 0; c < C; c++) {
        const i = r * C + c, X = c * gx - 40, Y = r * gy - 40; let ax = -x[i] * K, ay = -y[i] * K;
        if (c) { ax += (x[i - 1] - x[i]) * L; ay += (y[i - 1] - y[i]) * L; } if (c < C - 1) { ax += (x[i + 1] - x[i]) * L; ay += (y[i + 1] - y[i]) * L; } if (r) { ax += (x[i - C] - x[i]) * L; ay += (y[i - C] - y[i]) * L; } if (r < R - 1) { ax += (x[i + C] - x[i]) * L; ay += (y[i + C] - y[i]) * L; }
        for (const p of st.hits) if (p[2] < .16) { const dx = X - p[0], dy = Y - p[1], q = dx * dx + dy * dy, f = Math.exp(-q / 9000) * 10500 * pc(v.power) / Math.sqrt(q + 900); ax += dx * f; ay += dy * f; }
        const dx = X - cover.x, dy = Y - cover.y, q = Math.sqrt(dx * dx + dy * dy) + 1, f = Math.exp(-((q - 130) ** 2) / 12000) * a.bass * 9000 * pc(v.lens) / q; ax += dx * f; ay += dy * f;
        const damp = Math.exp(-d * 4.4); u[i] = (u[i] + ax * d) * damp; s[i] = (s[i] + ay * d) * damp;
      }
      for (let i = 0; i < n; i++) { x[i] = clamp(x[i] + u[i] * d, -70, 70); y[i] = clamp(y[i] + s[i] * d, -70, 70); }
      const px = (i) => (i % C) * gx - 40 + x[i], py = (i) => Math.floor(i / C) * gy - 40 + y[i];
      // shadow of the net on the ground, then the threads in three strengths, then the knots
      g.lineJoin = 'round'; g.beginPath(); for (let r = 0; r < R; r++) for (let c = 0; c < C; c++) { const i = r * C + c; c ? g.lineTo(px(i) + 5, py(i) + 8) : g.moveTo(px(i) + 5, py(i) + 8); } for (let c = 0; c < C; c++) for (let r = 0; r < R; r++) { const i = r * C + c; r ? g.lineTo(px(i) + 5, py(i) + 8) : g.moveTo(px(i) + 5, py(i) + 8); } g.strokeStyle = 'rgba(0,0,0,.5)'; g.lineWidth = 2.6; g.stroke();
      for (let k = 0; k < 4; k++) { g.beginPath(); for (let r = 0; r < R; r++) for (let c = 0; c < C; c++) { const i = r * C + c, e = Math.abs(x[i]) + Math.abs(y[i]), z = e > 22 ? 3 : e > 10 ? 2 : e > 3.5 ? 1 : 0; if (z !== k) continue; if (c < C - 1) { g.moveTo(px(i), py(i)); g.lineTo(px(i + 1), py(i + 1)); } if (r < R - 1) { g.moveTo(px(i), py(i)); g.lineTo(px(i + C), py(i + C)); } } g.strokeStyle = [hue(-24, .5, -4), hue(0, .85, 4), hue(26, 1, 14), 'rgba(255,250,240,.95)'][k]; g.lineWidth = 1.1 + k * .55; g.stroke(); }
      const sp = still(st, 'knot', accent, 24, 24, 2, (c) => { c.fillStyle = glow(c, 12, 12, 12, hue(20, .9, 22)); c.fillRect(0, 0, 24, 24); c.fillStyle = '#fff'; c.beginPath(); c.arc(12, 12, 3, 0, TAU); c.fill(); });
      for (let i = 0; i < n; i++) { const e = Math.abs(x[i]) + Math.abs(y[i]), z = 5 + Math.min(30, e) * .75; if (e > 2) g.drawImage(sp, px(i) - z / 2, py(i) - z / 2, z, z); }
    },
  });

  // 8. Strings of pearls: a pearl swells where the sound is and hands it on to its neighbour.
  add({
    name: 'Намисто', from: ['Cavalier', 'https://github.com/NickvisionApps/Cavalier'],
    defs: { rows: ['Разків', 3, 8, 1, 6], beads: ['Намистин', 14, 36, 1, 25], grow: ['Як росте', 30, 200, 5, 100, '%'] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent }) {
      g.drawImage(still(st, 'bg', accent, w, h, 1, (c) => {
        c.fillStyle = hue(0, 1, -34); c.fillRect(0, 0, w, h); c.fillStyle = 'rgba(8,6,14,.55)'; c.fillRect(0, 0, w, h);
        for (let i = 0; i < 15; i++) { const x = i * 72 - 30 + rnd(i, 5) * 26; c.fillStyle = line(c, x, 0, x + 86, 0, 'rgba(0,0,0,0)', 'rgba(0,0,0,.42)', 'rgba(255,255,255,.1)', 'rgba(0,0,0,0)'); c.beginPath(); c.moveTo(x, 0); c.bezierCurveTo(x + 30, h * .3, x - 26, h * .66, x + 12, h); c.lineTo(x + 98, h); c.bezierCurveTo(x + 60, h * .66, x + 116, h * .3, x + 86, 0); c.fill(); }
        c.fillStyle = glow(c, w * .22, -40, 640, 'rgba(255,240,225,.36)'); c.fillRect(0, 0, w, h); finish(c, w, h, .7);
      }), 0, 0, w, h);
      const T = [0, 1, 2, 3].map((i) => still(st, `b${i}`, accent, 64, 64, 2, (c) => { // a pearl: body, warm reflected light below, the window in it
        c.fillStyle = glow(c, 36, 42, 27, 'rgba(0,0,0,.55)'); c.fillRect(0, 0, 64, 64); const f = c.createRadialGradient(24, 21, 2, 32, 32, 25), k = [0, 24, -28, 50][i]; f.addColorStop(0, '#fff'); f.addColorStop(.3, hue(k, 1, 30)); f.addColorStop(.72, hue(k, 1, 4)); f.addColorStop(1, hue(k - 14, 1, -24)); c.fillStyle = f; c.beginPath(); c.arc(32, 32, 24, 0, TAU); c.fill();
        c.strokeStyle = hue(k + 30, .7, 24); c.lineWidth = 2; c.beginPath(); c.arc(32, 32, 21, .5, 1.9); c.stroke(); c.fillStyle = 'rgba(255,255,255,.95)'; c.beginPath(); c.ellipse(24, 21, 6, 3.8, -.7, 0, TAU); c.fill(); c.fillStyle = 'rgba(0,0,0,.4)'; c.beginPath(); c.arc(9.5, 32, 1.6, 0, TAU); c.arc(54.5, 32, 1.6, 0, TAU); c.fill();
      }));
      const n = v.beads, E = (st.E ||= Array.from({ length: 8 }, () => new Float32Array(40))); st.f = (st.f || 0) + dt * 26; const steps = Math.min(4, Math.floor(st.f)); st.f -= steps;
      for (let r = 0; r < v.rows; r++) {
        const e = E[r], b = clamp(a.bands[Math.round(r / (v.rows - 1) * 26)] * 1.35, 0, 1), odd = r % 2;
        for (let s = 0; s < steps; s++) { if (odd) { for (let i = 0; i < n - 1; i++) e[i] = e[i + 1] * .975; e[n - 1] = b; } else { for (let i = n - 1; i > 0; i--) e[i] = e[i - 1] * .975; e[0] = b; } }
        const y0 = lerp(34, h * .74, r / (v.rows - 1)), sag = 54 + r * 5, sw = calm() ? 0 : Math.sin(t * .8 + r) * 6, at = (i) => { const q = (i + .5 + (odd ? -st.f : st.f) * 0) / n, x = q * (w + 40) - 20, y = y0 + (1 - (q * 2 - 1) ** 2) * sag - 34 + sw * Math.sin(q * Math.PI) + e[i] * 8; return [x, y]; };
        g.strokeStyle = 'rgba(255,236,214,.75)'; g.lineWidth = 1.4; g.beginPath(); for (let i = 0; i < n; i++) { const [x, y] = at(i); i ? g.lineTo(x, y) : g.moveTo(-10, y); g.lineTo(x, y); } g.lineTo(w + 10, at(n - 1)[1]); g.stroke();
        for (let i = 0; i < n; i++) { const [x, y] = at(i), big = i % 6 === 3, z = (w / n) * (big ? 1.06 : .74) * (.62 + e[i] * 1.05 * pc(v.grow)) * 1.34; if (e[i] > .45) { g.fillStyle = glow(g, x, y, z * 1.1, hue([0, 24, -28, 50][(i + r) % 4], (e[i] - .4) * .9, 22)); g.fillRect(x - z * 1.1, y - z * 1.1, z * 2.2, z * 2.2); } g.drawImage(T[big ? 3 : (i + r) % 3], x - z / 2, y - z / 2, z, z); }
      }
    },
  });

  // 9. Two decks: running tracks above and below, the past grows dim, the moment is a bright line.
  add({
    name: 'Дві доріжки', from: ['Mixxx', 'https://github.com/mixxxdj/mixxx'],
    defs: { zoom: ['Масштаб', 50, 200, 10, 100, '%'], high: ['Висота хвилі', 40, 160, 5, 100, '%'] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent, cover }) {
      const N = 420, L = (st.L ||= Array.from({ length: N }, (_, i) => [guess(N - i, 2), guess(N - i, 13), guess(N - i, 25), (N - i) % 30 === 0 ? 1 : 0])), A = [84, cover.y, 398], cx = [176, w - 176];
      g.drawImage(still(st, 'bg', accent, w, h, 1.3, (c) => {
        c.fillStyle = line(c, 0, 0, w * .4, h, '#2b2c35', '#15161c', '#0d0e12'); c.fillRect(0, 0, w, h); for (let i = 0; i < 260; i++) { c.fillStyle = `rgba(255,255,255,${rnd(i, 2) * .025})`; c.fillRect(0, rnd(i, 1) * h, w, 1); }
        for (const y of [A[0], A[2]]) { c.fillStyle = '#050508'; c.beginPath(); c.roundRect(14, y - 62, w - 28, 116, 9); c.fill(); c.strokeStyle = 'rgba(255,255,255,.28)'; c.lineWidth = 1.2; c.beginPath(); c.moveTo(22, y + 55); c.lineTo(w - 22, y + 55); c.stroke(); c.fillStyle = line(c, 0, y - 62, 0, y - 40, 'rgba(0,0,0,.9)', 'rgba(0,0,0,0)'); c.fillRect(14, y - 60, w - 28, 22); }
        for (const x of cx) { c.fillStyle = glow(c, x + 8, A[1] + 12, 112, 'rgba(0,0,0,.95)'); c.fillRect(x - 120, A[1] - 110, 250, 250); c.fillStyle = line(c, x - 80, A[1] - 80, x + 80, A[1] + 80, '#e9ebf2', '#7a7e8b', '#2a2c34'); c.beginPath(); c.arc(x, A[1], 93, 0, TAU); c.fill(); for (let i = 0; i < 72; i++) { const q = i / 72 * TAU; c.fillStyle = 'rgba(0,0,0,.5)'; c.beginPath(); c.arc(x + Math.cos(q) * 89, A[1] + Math.sin(q) * 89, 1.7, 0, TAU); c.fill(); } }
      }), 0, 0, w, h);
      st.f = (st.f || 0) + dt * 60 * (calm() ? 0 : 1); while (st.f >= 1) { st.f--; const r = L.pop(); r[0] = a.bass; r[1] = a.mid; r[2] = a.high; r[3] = st.b ? 1 : 0; st.b = 0; L.unshift(r); } if (a.beat) st.b = 1;
      // platters with a marked disc
      st.r = (st.r || 0) + dt * 3.5 * (calm() ? 0 : 1);
      const disc = still(st, 'disc', accent, 160, 160, 2, (c) => { c.fillStyle = '#101116'; c.beginPath(); c.arc(80, 80, 79, 0, TAU); c.fill(); for (let r = 30; r < 78; r += 2.2) { c.strokeStyle = `rgba(255,255,255,${.03 + rnd(r, 1) * .08})`; c.lineWidth = .8; c.beginPath(); c.arc(80, 80, r, 0, TAU); c.stroke(); } c.fillStyle = hue(0, 1, 2); c.beginPath(); c.arc(80, 80, 27, 0, TAU); c.fill(); c.fillStyle = hue(30, 1, 14); c.beginPath(); c.arc(80, 80, 27, -.5, .9); c.lineTo(80, 80); c.fill(); c.fillStyle = '#fff'; c.fillRect(78.4, 4, 3.2, 46); c.fillStyle = '#e9ebf2'; c.beginPath(); c.arc(80, 80, 3.6, 0, TAU); c.fill(); });
      cx.forEach((x, i) => { g.save(); g.translate(x, A[1]); g.rotate(st.r * (i ? -1 : 1)); g.drawImage(disc, -80, -80, 160, 160); g.restore(); g.save(); g.translate(x, A[1]); for (const o of [-.9, 2.24]) { g.fillStyle = 'rgba(255,255,255,.14)'; g.beginPath(); g.moveTo(0, 0); g.arc(0, 0, 78, o - .22, o + .16); g.fill(); } g.lineWidth = 4; g.strokeStyle = hue(i ? 40 : 0, .35 + a.pulse * .65, 8); g.beginPath(); g.arc(0, 0, 97, 0, TAU); g.stroke(); g.restore(); });
      const step = 2.1 * pc(v.zoom), HH = 70 * pc(v.high);
      [[A[0], -1, w - 96], [A[2], 1, 96]].forEach(([y, dir, x0], lane) => {
        g.save(); g.beginPath(); g.roundRect(14, y - 62, w - 28, 116, 9); g.clip(); const M = Math.min(N, Math.ceil((w - 96) / step)), cy = y - 4;
        for (let i = 0; i < M; i++) if (L[i][3]) { const x = x0 + dir * (i + st.f) * step; g.fillStyle = 'rgba(255,255,255,.2)'; g.fillRect(x - .6, y - 62, 1.2, 116); g.fillStyle = '#ff4a3a'; g.beginPath(); g.moveTo(x - 4.5, y - 62); g.lineTo(x + 4.5, y - 62); g.lineTo(x, y - 54); g.fill(); }
        for (const [k, col, s] of lane ? [[0, hue(40, 1, 0), 1], [1, hue(62, 1, 16), .68], [2, '#fff', .42]] : [[0, hue(0, 1, 0), 1], [1, hue(-32, 1, 14), .68], [2, '#fff', .42]]) {
          g.beginPath(); for (const up of [-1, 1]) for (let q = 0; q < M; q++) { const i = up < 0 ? q : M - 1 - q, r = L[i], z = (r[k] ** 1.25 * s + .015) * (.72 + .5 * rnd(i % 2 + Math.round(r[0] * 999), k + 3)), x = x0 + dir * (i + st.f) * step; g.lineTo(x, cy + up * z * HH); } g.closePath(); g.fillStyle = col; g.fill();
        }
        g.fillStyle = line(g, x0, 0, x0 + dir * (w - 96), 0, 'rgba(5,5,8,0)', 'rgba(5,5,8,.3)', 'rgba(5,5,8,.86)'); g.fillRect(14, y - 62, w - 28, 116);
        g.fillStyle = glow(g, x0, y, 60, `rgba(255,255,255,${(.16 + a.pulse * .34).toFixed(2)})`); g.fillRect(x0 - 60, y - 62, 120, 116); g.fillStyle = '#fff'; g.fillRect(x0 - 1.4, y - 62, 2.8, 116); g.restore();
        for (let i = 0; i < 12; i++) { const on = i / 12 < (lane ? a.mid : a.bass) * 1.15; g.fillStyle = on ? (i > 9 ? '#ff4a3a' : i > 7 ? '#ffc53a' : '#49d778') : 'rgba(255,255,255,.1)'; g.fillRect(lane ? 34 + i * 4.1 : w - 82 + i * 4.1, y - 10, 3, 14); }
      });
    },
  });

  // 10. Drawings in wax crayon that sing in turn, each with its own part of the sound.
  const KID = [['o', 118, 128, 62, 2, '#e4572e'], ['tri', 792, 118, 70, 8, '#2e86ab'], ['o', 852, 306, 50, 13, '#f2a541'], ['sq', 206, 324, 58, 5, '#3f9b63'], ['wig', 320, 78, 46, 18, '#8e4585'], ['drop', 664, 372, 44, 22, '#d6336c'], ['wig', 660, 66, 40, 27, '#4361c2']];
  const shapeOf = (kind, r) => { const p = []; for (let i = 0; i < 28; i++) { const q = i / 28 * TAU - Math.PI / 2; let x = Math.cos(q) * r, y = Math.sin(q) * r; if (kind === 'tri') { const k = r * 1.12 / Math.max(Math.cos((((q + Math.PI / 2) % (TAU / 3)) + TAU / 3) % (TAU / 3) - Math.PI / 3) * 2, .9); x = Math.cos(q) * k * 1.7 * .74; y = Math.sin(q) * k * 1.7 * .74; } if (kind === 'sq') { const k = r / Math.max(Math.abs(Math.cos(q)), Math.abs(Math.sin(q))) * .92; x = Math.cos(q) * Math.min(k, r * 1.18); y = Math.sin(q) * Math.min(k, r * 1.18); } if (kind === 'drop') { y -= Math.max(0, -Math.sin(q)) ** 6 * r * .55; } if (kind === 'wig') { const k = 1 + .13 * Math.sin(q * 7); x *= k * 1.12; y *= k * .86; } p.push(x, y); } return p; };
  add({
    name: 'Співочі кола', from: ['Chrome Music Lab', 'https://musiclab.chromeexperiments.com/Kandinsky/'],
    defs: { hop: ['Стрибки', 0, 200, 10, 100, '%'], mouth: ['Роти', 40, 180, 10, 100, '%'] },
    draw(g, w, h, a, { v, st, t, dt, hue, accent }) {
      g.drawImage(still(st, 'paper', accent, w, h, 1.2, (c) => {
        c.fillStyle = '#f6eedd'; c.fillRect(0, 0, w, h); for (let i = 0; i < 1500; i++) { c.strokeStyle = i % 2 ? 'rgba(120,90,50,.09)' : 'rgba(255,255,255,.5)'; c.lineWidth = .8; const x = rnd(i, 1) * w, y = rnd(i, 2) * h, q = rnd(i, 3) * TAU; c.beginPath(); c.moveTo(x, y); c.lineTo(x + Math.cos(q) * 6, y + Math.sin(q) * 6); c.stroke(); }
        // a crayon sky above, a crayon meadow below
        for (let i = 0; i < 210; i++) { const x = rnd(i, 7) * w, y = rnd(i, 8) ** 2 * 150; c.strokeStyle = `rgba(110,170,215,${.1 + rnd(i, 9) * .16})`; c.lineWidth = 3 + rnd(i, 10) * 4; c.beginPath(); c.moveTo(x - 60, y + 8); c.quadraticCurveTo(x, y - 5, x + 70, y + 3); c.stroke(); }
        for (let i = 0; i < 620; i++) { const x = rnd(i, 11) * w, y = h - 8 - rnd(i, 12) * 92 - Math.sin(x * .008) * 14; c.strokeStyle = `rgba(${90 + rnd(i, 13) * 60},${150 + rnd(i, 14) * 40},70,${.28 + rnd(i, 15) * .36})`; c.lineWidth = 2 + rnd(i, 16) * 2.4; c.beginPath(); c.moveTo(x, y + 16); c.quadraticCurveTo(x + 2, y + 4, x + (rnd(i, 17) - .5) * 16, y - 8); c.stroke(); }
        c.fillStyle = glow(c, 60, 0, 640, 'rgba(255,255,255,.55)'); c.fillRect(0, 0, w, h); const q = c.createRadialGradient(w / 2, h / 2, 300, w / 2, h / 2, 620); q.addColorStop(0, 'rgba(120,80,30,0)'); q.addColorStop(1, 'rgba(120,80,30,.34)'); c.fillStyle = q; c.fillRect(0, 0, w, h);
      }), 0, 0, w, h);
      const fr = calm() ? 0 : Math.floor(t * 7) % 3, M = (st.M ||= new Float32Array(KID.length)), J = (st.J ||= new Float32Array(KID.length));
      KID.forEach(([kind, x, y, r, band, col], i) => {
        const q = clamp((a.bands[band] + a.bands[Math.min(31, band + 2)]) * .85 * (1 + .5 * Math.sin(t * 1.4 + i * 2)), 0, 1); M[i] += (q - M[i]) * Math.min(1, dt * (q > M[i] ? 26 : 9)); if (a.beat && (Math.round(t * 2) + i) % 2 === 0) J[i] = 1; J[i] = Math.max(0, J[i] - dt * 3);
        const m = M[i], up = calm() ? 0 : Math.sin(J[i] * Math.PI) * 20 * pc(v.hop), sq = calm() ? 0 : (J[i] < .16 && J[i] > 0 ? .07 : 0) - m * .05;
        const body = still(st, `k${i}${fr}`, 1, 190, 210, 2, (c) => { // three drawings of each one, shown in turn, so the line trembles
          const p = shapeOf(kind, r), s = i * 40 + fr * 9; c.translate(95, 105); c.lineCap = c.lineJoin = 'round'; for (let k = 0; k < p.length; k++) p[k] += (rnd(k, s) - .5) * 4.4; ring(c, p); c.save(); c.clip(); c.fillStyle = col; c.globalAlpha = .55; c.fillRect(-95, -105, 190, 210); c.globalAlpha = 1; c.strokeStyle = col; for (let k = -16; k < 18; k++) { c.lineWidth = 4.6 + rnd(k + 20, s) * 2.6; c.globalAlpha = .55 + rnd(k + 20, s + 1) * .45; c.beginPath(); c.moveTo(k * 9 - 40, -96); c.lineTo(k * 9 + 34 + rnd(k + 20, s + 2) * 8, 96); c.stroke(); } c.globalAlpha = .34; c.fillStyle = glow(c, -r * .4, -r * .5, r * 1.1, 'rgba(255,255,255,1)'); c.fillRect(-95, -105, 190, 210); c.restore();
          for (let o = 0; o < 2; o++) { const z = p.map((e, k) => e + (rnd(k, s + 4 + o) - .5) * 3); ring(c, z); c.strokeStyle = 'rgba(42,28,32,.82)'; c.lineWidth = 2.6 - o; c.stroke(); }
        });
        const by = y + r + 12; g.fillStyle = 'rgba(80,50,20,.2)'; g.beginPath(); g.ellipse(x, by + 8, r * (.8 - up * .012), 7, 0, 0, TAU); g.fill();
        g.save(); g.translate(x, y - up); g.rotate(Math.sin(t * 1.6 + i) * .05 * (calm() ? 0 : 1) + (m - .3) * .06 * (i % 2 ? 1 : -1)); g.scale(1 + sq, 1 - sq);
        g.drawImage(body, -95, -105, 190, 210); const ink = '#2a1c20', o = (kind === 'tri' ? .26 : 0) * r, e = r * .3, mo = r * (.1 + m * .42 * pc(v.mouth)), blink = (t + i * 1.7) % 3.9 < .12;
        g.lineCap = 'round'; g.strokeStyle = ink; g.fillStyle = ink; for (const s of [-1, 1]) { if (blink || m > .62) { g.lineWidth = 2.6; g.beginPath(); g.arc(s * e, o - r * .14, r * .12, Math.PI * 1.1, Math.PI * 1.9); g.stroke(); } else { g.beginPath(); g.ellipse(s * e, o - r * .18, r * .075, r * .11, 0, 0, TAU); g.fill(); g.fillStyle = '#fff'; g.beginPath(); g.arc(s * e - 1.6, o - r * .21, r * .03 + .4, 0, TAU); g.fill(); g.fillStyle = ink; } }
        g.fillStyle = 'rgba(255,120,120,.5)'; for (const s of [-1, 1]) { g.beginPath(); g.ellipse(s * e * 1.75, o + r * .08, r * .13, r * .08, 0, 0, TAU); g.fill(); }
        g.fillStyle = '#4a1020'; g.beginPath(); g.ellipse(0, o + r * .3, r * (.2 + m * .07), mo * .8 + 1, 0, 0, TAU); g.fill(); g.lineWidth = 2; g.stroke(); if (m > .2) { g.fillStyle = '#ff7d8c'; g.beginPath(); g.ellipse(0, o + r * .3 + mo * .42, r * .13, mo * .3, 0, 0, TAU); g.fill(); }
        // what it sings: little loops of crayon that rise from the mouth
        if (m > .25) { g.strokeStyle = col; g.globalAlpha = Math.min(1, m * 1.3); g.lineWidth = 3.4; for (const s of [-1, 1]) { g.beginPath(); const R = r * 1.22 + Math.sin(t * 9 + i) * 2; g.arc(0, 0, R, s < 0 ? Math.PI - .3 : -.3, s < 0 ? Math.PI + .3 : .3); g.stroke(); if (m > .5) { g.beginPath(); g.arc(0, 0, R + 10, s < 0 ? Math.PI - .22 : -.22, s < 0 ? Math.PI + .22 : .22); g.stroke(); } } g.globalAlpha = 1; }
        g.restore();
      });
    },
  });
})();
