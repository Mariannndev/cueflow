'use strict';
// The visualizer: the sound drawn behind the covers, in time with the music. The app sends the spectrum about
// 30 times a second (only while something here asks for it); between frames the bars ease, so it runs smooth at 60.
// Other parts (the moving backgrounds) get the same frames as an 'audioframe' event.

Object.assign(Words.uk, {
  viz: 'Візуалізатор', vizScene: 'Вигляд', vizStrength: 'Сила',
  vizScenes: { off: 'Вимкнено', bars: 'Стовпчики знизу', ring: 'Кільце навколо обкладинки', wave: 'Хвиля', glow: 'Сяйво в такт',
    ribbons: 'Північне сяйво' },
});
Object.assign(Words.en, {
  viz: 'Visualizer', vizScene: 'Look', vizStrength: 'Strength',
  vizScenes: { off: 'Off', bars: 'Bars at the bottom', ring: 'Ring around the cover', wave: 'Wave', glow: 'Glow on the beat',
    ribbons: 'Aurora' },
});

Picks.words('vizScenes', 'music');

const Viz = (() => {
  const N = 32;
  const V = { scene: 'off', strength: 100, ...Glow.defaults, ...stored('viz', null) };
  if (!Object.hasOwn(Words.uk.vizScenes, V.scene)) V.scene = 'off';
  Glow.normalize(V);
  Fields.normalize(V);
  // Strength for the other scenes remains independent when the glow is adjusted or reset.
  V.vizStrength = clamp(Number.isFinite(V.vizStrength) ? V.vizStrength : V.strength, 40, 160);
  const cv = el('canvas');
  cv.id = 'viz';
  $('#bg').append(cv); // above the backgrounds and their shade, under the covers
  const g = cv.getContext('2d');
  const want = new Float32Array(N), now = new Float32Array(N);
  let bass = 0, pulse = 0, level = 0, last = 0, lastFrame = 0, raf = 0, w = 0, h = 0, dpr = 1, accent = '#ffffff', accentAt = 0;

  // ---------- frames in ----------
  function frame(f) {
    lastFrame = performance.now();
    const b = f.bands || [];
    for (let i = 0; i < N; i++) want[i] = +b[i] || 0;
    bass = f.bass || 0; pulse = Math.max(pulse, f.pulse || 0); level = f.level || 0;
    document.dispatchEvent(new CustomEvent('audioframe', { detail: f }));
    wake();
  }
  document.addEventListener('stage-audio', (e) => frame(e.detail));
  // In the demo there is no sound: a made-up one shows what it looks like.
  let demoTimer = 0;
  function demoFrame() {
    const t = performance.now() / 1000, beat = (t * 2) % 1;
    frame({ level: .6, bass: .5 + .4 * Math.max(0, 1 - beat * 4), mid: .5, high: .4, pulse: beat < .1 ? 1 : 0,
      bands: Array.from({ length: N }, (_, i) => Math.max(0, .75 - i / 50 + .25 * Math.sin(t * 3 + i * .7) * Math.sin(t * 1.3 + i * .21) + (i < 4 ? .3 * Math.max(0, 1 - beat * 4) : 0))) });
  }
  function syncDemo() {
    const active = S.demo && effective !== 'off' && !document.hidden && !reduced.matches && (!Fields.has(effective) || S.playing);
    if (active && !demoTimer) demoTimer = setInterval(demoFrame, 33);
    if (!active && demoTimer) { clearInterval(demoTimer); demoTimer = 0; }
  }
  for (const ev of ['visibilitychange', 'stage-demo', 'stage-prefs']) document.addEventListener(ev, () => { syncDemo(); wake(); });
  reduced.addEventListener('change', () => { syncDemo(); wake(); });
  new MutationObserver(() => { syncDemo(); wake(); }).observe(document.body, { attributes: true, attributeFilter: ['class'] });

  // Keep the saved preset intact. Only suppress a glow once a video is actually on
  // screen. Buffering or pausing on a visible frame must not flash the effect back on.
  const root = document.documentElement;
  const videos = [$('#clip'), $('#localvideo'), $('#canvas')];
  let effective;
  function syncScene() {
    const hidden = V.scene === 'glow' && V.hideVideo && !root.classList.contains('no-video')
      && videos.some(layer => layer.classList.contains('on'));
    const next = hidden ? 'off' : V.scene;
    root.classList.toggle('glow-suppressed', hidden);
    if (next === effective) return;
    effective = next;
    root.dataset.viz = next;
    if (next !== 'glow') Glow.release();
    if (!Fields.has(next)) Fields.release();
    if (!Picks.has(next)) Picks.release();
    size();
    syncDemo();
    post({ cmd: 'audio', who: 'viz', on: next !== 'off' });
    if (next !== 'off') { readAccent(); wake(); }
  }
  const observeVideo = new MutationObserver(syncScene);
  for (const layer of [...videos, root]) observeVideo.observe(layer, { attributes: true, attributeFilter: ['class'] });

  // ---------- drawing ----------
  function size() {
    if (effective === 'off') {
      if (cv.width || cv.height) cv.width = cv.height = 0;
      if (raf) cancelAnimationFrame(raf);
      raf = w = h = last = 0;
      return;
    }
    dpr = Math.min(2, devicePixelRatio || 1);
    w = innerWidth; h = innerHeight;
    const x = Math.round(w * dpr), y = Math.round(h * dpr);
    if (cv.width !== x || cv.height !== y) { cv.width = x; cv.height = y; }
  }
  addEventListener('resize', () => { size(); wake(); });
  function wake() { if (!raf && effective !== 'off' && !document.hidden) raf = requestAnimationFrame(draw); }
  document.addEventListener('visibilitychange', wake);

  // The cover's colour as numbers (the canvas reads any CSS colour and gives it back as #rrggbb).
  let rgb = '255,255,255';
  function readAccent() {
    g.fillStyle = '#fff';
    g.fillStyle = getComputedStyle(document.documentElement).getPropertyValue('--accent').trim() || '#fff';
    accent = g.fillStyle;
    const m = /^#(..)(..)(..)$/.exec(accent);
    rgb = m ? m.slice(1).map((x) => parseInt(x, 16)).join(',') : (/\d+\s*,\s*\d+\s*,\s*\d+/.exec(accent)?.[0] || '255,255,255');
  }
  const color = (a) => `rgba(${rgb},${a.toFixed(3)})`;
  function draw(t) {
    raf = 0;
    if (effective === 'off') { g.clearRect(0, 0, cv.width, cv.height); return; }
    if (document.hidden) return;
    if (last && t - last < frameBudget(t, t - last)) { wake(); return; }
    const dt = Math.min(.1, (t - (last || t)) / 1000); last = t;
    if (t - accentAt > 1000) { accentAt = t; readAccent(); }
    const quiet = t - lastFrame > 400; // the app stopped sending: everything sinks to zero
    let alive = 0;
    const k = 1 - Math.exp(-dt * 18), fall = 1 - Math.exp(-dt * 6);
    for (let i = 0; i < N; i++) {
      const target = quiet ? 0 : want[i];
      now[i] += (target - now[i]) * (target > now[i] ? k : fall);
      alive += now[i];
    }
    pulse *= Math.exp(-dt * 7);
    const s = V.vizStrength / 100;
    g.setTransform(dpr, 0, 0, dpr, 0, 0);
    g.clearRect(0, 0, w, h);
    const keep = Fields.has(effective)
      ? Fields.draw(g, effective, V.fields[effective], { dt, w, h, s, now, bass, pulse, level, quiet, rgb, accent, playing: S.playing })
      : Picks.has(effective) ? Picks.music(g, effective, { dt, w, h, dpr, centre: centre() })
      : (scenes[effective]?.(s), false);
    if (alive > .01 || !quiet || keep) raf = requestAnimationFrame(draw); // at rest: 0 fps until the next frame
    else last = 0;
  }
  // The middle cover: where the ring and the glow sit.
  function centre() {
    const c = $('.card.mid .cover')?.getBoundingClientRect();
    return c && c.width ? { x: c.left + c.width / 2, y: c.top + c.height / 2, r: c.width / 2 } : { x: w / 2, y: h / 2, r: 120 };
  }
  // Both halves mirror the spectrum: the bass in the middle, the treble at the edges.
  const mirrored = (i, count) => now[Math.min(N - 1, Math.floor(Math.abs(i - (count - 1) / 2) / (count / 2) * N))];

  const scenes = {
    bars(s) {
      const count = Math.max(24, Math.min(96, Math.floor(w / 18))), gap = w / count, bw = Math.max(2, gap * .58), top = h * .22 * s;
      const grad = g.createLinearGradient(0, h, 0, h - top);
      grad.addColorStop(0, color(.6)); grad.addColorStop(1, color(.05));
      g.fillStyle = grad;
      for (let i = 0; i < count; i++) {
        const v = mirrored(i, count), bh = Math.max(2, v * top);
        g.beginPath();
        g.roundRect(i * gap + (gap - bw) / 2, h - bh, bw, bh + 6, [bw / 2, bw / 2, 0, 0]);
        g.fill();
      }
    },
    ring(s) {
      const c = centre(), count = 72, r0 = c.r + 12 + pulse * 6 * s, len = 56 * s;
      g.lineCap = 'round';
      g.lineWidth = Math.max(2, c.r * 2 * Math.PI / count * .42);
      g.strokeStyle = color(.85);
      g.shadowColor = accent; g.shadowBlur = 12 * s;
      g.beginPath();
      for (let i = 0; i < count; i++) {
        const a = i / count * Math.PI * 2 - Math.PI / 2, v = mirrored(i, count), l = 3 + v * len;
        const x = Math.cos(a), y = Math.sin(a);
        g.moveTo(c.x + x * r0, c.y + y * r0);
        g.lineTo(c.x + x * (r0 + l), c.y + y * (r0 + l));
      }
      g.stroke();
      g.shadowBlur = 0;
    },
    wave(s) {
      const mid = centre().y, amp = h * .2 * s, count = 64;
      for (const [side, alpha, width] of [[1, .8, 3], [-1, .35, 2]]) {
        g.beginPath();
        for (let i = 0; i <= count; i++) {
          const x = i / count * w, v = mirrored(Math.min(i, count - 1), count);
          const y = mid + side * v * amp * Math.sin(i / count * Math.PI) ** .35; // calm only at the very edges
          if (i === 0) g.moveTo(x, y);
          else { const px = (i - .5) / count * w; g.quadraticCurveTo(px, y, x, y); }
        }
        g.lineWidth = width;
        g.strokeStyle = color(alpha);
        g.shadowColor = accent; g.shadowBlur = 16 * s;
        g.stroke();
      }
      g.shadowBlur = 0;
    },
    glow() {
      const low = (now[0] + now[1] + now[2] + now[3]) / 4;
      Glow.draw(g, V, centre(), accent, low, pulse);
    },
  };

  // ---------- the look panel ----------
  function update(patch) {
    Object.assign(V, patch);
    store('viz', V);
    syncScene();
    wake();
  }
  document.addEventListener('look-render', (e) => {
    const box = e.detail, sel = el('select'), section = el('section', 'viz-settings'), options = el('div');
    for (const [v, t] of Object.entries(W.vizScenes)) { const o = el('option', '', t); o.value = v; sel.append(o); }
    sel.dataset.gallery = 'viz';
    sel.value = V.scene;
    const field = (text, control) => { const l = el('label', 'field'); l.append(el('span', '', text), control); return l; };
    function renderOptions() {
      options.replaceChildren();
      if (V.scene === 'glow') options.append(Glow.panel(V, update));
      else if (Picks.has(V.scene)) options.append(Picks.sliders(V.scene));
      else if (V.scene !== 'off') {
        const r = el('input');
        Object.assign(r, { type: 'range', min: 40, max: 160, step: 5 });
        r.value = V.vizStrength;
        paint(r);
        r.oninput = () => { paint(r); update({ vizStrength: +r.value }); };
        options.append(LookCards.range(field(W.vizStrength, r)));
        if (Fields.has(V.scene)) options.append(Fields.panel(V.scene, V.fields[V.scene], (patch) => {
          Object.assign(V.fields[V.scene], patch);
          update({ fields: V.fields });
        }));
      }
    }
    sel.onchange = () => {
      update({ scene: sel.value });
      renderOptions();
      if (V.scene === 'glow' || Fields.has(V.scene) || Picks.has(V.scene)) requestAnimationFrame(() => options.scrollIntoView({ block: 'nearest' }));
    };
    section.append(LookCards.heading('viz', W.viz), field(W.vizScene, sel), options);
    box.append(section);
    renderOptions();
  });
  syncScene();
  return { get scene() { return V.scene; } };
})();
