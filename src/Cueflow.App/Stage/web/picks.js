'use strict';
// The scenes for the music the owner picked in the gallery of looks. Their files come from the gallery unchanged
// (looks/<author>-<version>-<kind>.js) and get here what the gallery gave them: a registry, the materials, the sound
// and a canvas to draw on. A file is loaded only when one of its looks is chosen.

const lerp = (a, b, t) => a + (b - a) * t;

// The gallery's registry. The id of a look comes from the order of the calls in its file, the same as in the gallery.
const Looks = (() => {
  const all = new Map(), count = new Map();
  return {
    all,
    add(who, kind, look) {
      const v = +(document.currentScript?.dataset.v || 1), group = `${who}-${v > 1 ? `s${v}-` : ''}${kind}`;
      const n = (count.get(group) || 0) + 1;
      count.set(group, n);
      all.set(`${group}-${n}`, { ...look, who, kind, version: v, id: `${group}-${n}` });
    },
  };
})();

// Two looks read the song from the gallery's player: the line of the lyrics and where the song is.
const Gallery = (() => {
  function line(k) {
    const L = S.lyrics || [], ms = (position() - (S.lyricsShift || 0)) * 1000;
    let i = -1;
    for (let a = 0, b = L.length - 1; a <= b;) {
      const m = (a + b) >> 1;
      if (L[m][0] <= ms) { i = m; a = m + 1; } else b = m - 1;
    }
    return L[i + k]?.[1] || '';
  }
  const s = { get line() { return line(0); }, get nextLine() { return line(1); }, get pos() { return position(); },
    get dur() { return S.dur || 0; }, get playing() { return S.playing; } };
  return { app: { s }, state: s };
})();

const Picks = (() => {
  // id: [name, name in English, the English names of its settings]. The Ukrainian ones are in the look itself.
  const LIST = {
    'claude-s2-music-3': ['Кольорові луни', 'Colour echoes', { swing: 'Swing', late: 'Delay', dust: 'Dust' }],
  };

  const kindOf = () => 'music';
  const has = (id, kind) => typeof id === 'string' && Object.hasOwn(LIST, id) && (!kind || kindOf(id) === kind);
  const name = (id) => LIST[id][W === Words.uk ? 0 : 1];
  // The page's own version stamp, so a new version of a look is not taken from the cache.
  const stamp = document.currentScript?.src.split('?')[1] || '';
  const url = (file) => `looks/${file}${stamp ? '?' + stamp : ''}`;

  // ---------- loading ----------
  const loaded = new Map();
  function script(file) {
    if (!loaded.has(file)) loaded.set(file, new Promise((ok, fail) => {
      const s = el('script');
      s.dataset.v = /-s(\d)-/.exec(file)?.[1] || 1;
      s.onload = ok;
      s.onerror = () => fail(new Error(`No look file ${file}`));
      s.src = url(file + '.js');
      document.head.append(s);
    }));
    return loaded.get(file);
  }
  async function need(id) {
    if (Looks.all.has(id)) return Looks.all.get(id);
    await script('kit'); // the materials: --tx-metal, --tx-paper…
    const file = id.replace(/-\d+$/, '');
    if (file.startsWith('claude-')) await script('claude-bits'); // the small helpers Claude's files share
    await script(file);
    const look = Looks.all.get(id);
    if (!look) throw new Error(`No look ${id}`);
    return look;
  }

  // ---------- settings ----------
  const saved = stored('picks', null) || {};
  function values(look) {
    const out = {};
    for (const [k, d] of Object.entries(look.defs || {})) {
      const v = saved[look.id]?.[k];
      out[k] = Number.isFinite(v) ? clamp(v, d[1], d[2]) : d[4];
    }
    return out;
  }
  function sliders(id) {
    const box = el('div');
    need(id).then((look) => {
      if (!look.defs || !Object.keys(look.defs).length) return;
      const defs = {}, names = {};
      for (const [k, d] of Object.entries(look.defs)) {
        defs[k] = [d[1], d[2], d[3], d[4], d[5] ?? ''];
        names[k] = W === Words.uk ? d[0] : LIST[id][2][k] || d[0];
      }
      box.append(LookCards.sliders(name(id), defs, names, values(look), (change) => {
        saved[id] = { ...saved[id], ...change };
        store('picks', saved);
        if (M.id === id && M.env) Object.assign(M.env.v, change);
      }));
    }).catch((e) => console.error(e));
    return box;
  }
  // The names go into the lists of the layout and of the visualizer.
  function words(group, kind) {
    for (const id of Object.keys(LIST)) if (kindOf(id) === kind) {
      Words.uk[group][id] = LIST[id][0];
      Words.en[group][id] = LIST[id][1];
    }
  }
  function sample(id) {
    const s = el('span', 'look-sample pick'), img = el('img');
    s.setAttribute('aria-hidden', 'true');
    img.alt = '';
    img.loading = 'lazy';
    img.src = url(id + '.webp');
    s.append(img);
    return s;
  }

  // ---------- the songs as the looks know them ----------
  const toHex = (() => {
    const g = el('canvas').getContext('2d');
    return (c) => { g.fillStyle = NEUTRAL; g.fillStyle = c || NEUTRAL; return /^#/.test(g.fillStyle) ? g.fillStyle : NEUTRAL; };
  })();

  // ---------- the sound ----------
  // The app sends the spectrum about 30 times a second; the looks get it eased, with a beat that lasts one frame.
  const A = { bands: new Float32Array(32), bass: 0, mid: 0, high: 0, level: 0, pulse: 0, beat: false };
  const want = new Float32Array(32);
  let heardAt = 0, lastIn = -1e9, inPulse = 0, kick = false, song = 0, lastBeat = -1;
  document.addEventListener('audioframe', (e) => {
    const f = e.detail || {}, b = f.bands || [];
    for (let i = 0; i < 32; i++) want[i] = clamp(+b[i] || 0, 0, 1);
    const p = +f.pulse || 0;
    if (p > .55 && p > inPulse + .2) kick = true;
    inPulse = p;
    lastIn = performance.now();
  });
  // The demo has no sound: the gallery's made-up one (a kick, a snare, hats and a slow tune).
  function synth(dt) {
    song += dt;
    const b = song * 112 / 60, f = b % 1, n = Math.floor(b);
    if (n !== lastBeat) { lastBeat = n; if (n % 16 !== 15) kick = true; }
    const low = Math.exp(-f * 7), snare = n % 2 ? Math.exp(-f * 9) : 0, hat = Math.exp(-((b * 2) % 1) * 8), swell = .72 + .28 * Math.sin(song * .31);
    for (let i = 0; i < 32; i++) {
      const k = i < 5 ? low * (1 - i * .13) : 0;
      const m = i > 3 && i < 22 ? .45 * (.5 + .5 * Math.sin(song * (1.3 + i * .11) + i * 1.7)) * (.6 + .4 * Math.sin(song * 2.1 + i * .5)) + snare * .35 : 0;
      const top = i > 18 ? hat * .5 * (1 - (i - 18) / 22) : 0;
      want[i] = clamp((k + m + top + .07) * swell, 0, 1);
    }
  }
  function hear(dt, t) {
    if (t === heardAt) return; // asked once a frame
    heardAt = t;
    A.beat = false;
    if (performance.now() - lastIn > 400) { if (S.demo && S.playing) synth(dt); else want.fill(0); }
    const up = 1 - Math.exp(-dt * 24), down = 1 - Math.exp(-dt * 7);
    for (let i = 0; i < 32; i++) A.bands[i] += (want[i] - A.bands[i]) * (want[i] > A.bands[i] ? up : down);
    if (kick) { kick = false; A.beat = true; A.pulse = 1; }
    A.pulse *= Math.exp(-dt * 6);
    const avg = (from, to) => { let x = 0; for (let i = from; i < to; i++) x += A.bands[i]; return x / (to - from); };
    A.bass = avg(0, 4); A.mid = avg(5, 18); A.high = avg(19, 32); A.level = avg(0, 32);
  }

  // ---------- the scenes for the music ----------
  const M = { id: null, look: null, env: null, mood: 0, accentAt: 0, failed: new Set(), canvas: null };
  const tint = { hex: NEUTRAL, rgb: [207, 210, 220], hsl: [228, 14, 84] };
  function readAccent() {
    const hex = toHex(getComputedStyle(document.documentElement).getPropertyValue('--accent').trim());
    if (hex === tint.hex) return;
    const m = [1, 3, 5].map((i) => parseInt(hex.slice(i, i + 2), 16)), [r, g, b] = m.map((x) => x / 255);
    const mx = Math.max(r, g, b), mn = Math.min(r, g, b), d = mx - mn, l = (mx + mn) / 2;
    const h = d ? (mx === r ? ((g - b) / d) % 6 : mx === g ? (b - r) / d + 2 : (r - g) / d + 4) * 60 : 0;
    Object.assign(tint, { hex, rgb: m, hsl: [(h + 360) % 360, d ? Math.round(100 * d / (1 - Math.abs(2 * l - 1))) : 0, Math.round(l * 100)] });
  }
  function scene(look) {
    const env = { v: values(look), st: {}, t: 0, dt: 0, w: 960, h: 540, cover: { x: 480, y: 238, r: 105 }, playing: true,
      accent: tint.hex, rgb: tint.rgb, hsl: tint.hsl,
      color: (o = 1) => `rgba(${env.rgb},${clamp(o, 0, 1).toFixed(3)})`,
      hue: (deg, o = 1, light = 0) => `hsla(${((env.hsl[0] + deg) % 360 + 360) % 360} ${env.hsl[1]}% ${clamp(env.hsl[2] + light, 0, 100)}% / ${clamp(o, 0, 1).toFixed(3)})` };
    return env;
  }
  // The visualizer calls this every frame. The scene is drawn in the gallery's units, 540 high and as wide as the
  // screen needs, with the middle cover in the middle; it fades with play and pause. True: keep drawing.
  function music(g, id, o) {
    if (M.id !== id) {
      release();
      M.id = id;
      need(id).then((look) => { if (M.id === id) { M.look = look; M.env = scene(look); } })
        .catch((e) => { console.error(e); M.failed.add(id); });
    }
    M.canvas = g.canvas;
    if (!M.look) return !M.failed.has(id);
    const t = performance.now();
    if (t - M.accentAt > 1000) { M.accentAt = t; readAccent(); }
    hear(o.dt, t);
    M.mood += ((S.playing ? 1 : 0) - M.mood) * (1 - Math.exp(-o.dt * (S.playing ? 5 : 3)));
    g.canvas.style.opacity = M.mood.toFixed(3);
    if (!S.playing && M.mood < .005) return false;
    const c = o.centre, k = o.h / 540, half = Math.max(c.x, o.w - c.x), w = 2 * half / k, env = M.env;
    env.t += o.dt;
    Object.assign(env, { dt: o.dt, w, h: 540, playing: S.playing, accent: tint.hex, rgb: tint.rgb, hsl: tint.hsl });
    Object.assign(env.cover, { x: w / 2, y: c.y / k, r: c.r / k });
    g.setTransform(o.dpr * k, 0, 0, o.dpr * k, o.dpr * (c.x - half), 0);
    g.save();
    try { M.look.draw(g, w, 540, A, env); } catch (e) { console.error(e); M.failed.add(id); M.look = null; }
    g.restore();
    return true;
  }
  function release() {
    if (M.canvas) M.canvas.style.opacity = '';
    Object.assign(M, { id: null, look: null, env: null, mood: 0, canvas: null });
  }

  return { has, words, sample, sliders, music, release };
})();
