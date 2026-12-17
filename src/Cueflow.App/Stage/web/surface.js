'use strict';
// The island and the mini player drawn by a page: one look from the gallery of looks in a small transparent window
// that the app keeps on top. The app sends the song, the state and the sound; the page sends back what was pressed.
// The look files and the helpers they get (app.btn, app.drag…) are the gallery's own, so a look behaves as it did there.

const $ = (s, r = document) => r.querySelector(s);
const $$ = (s, r = document) => [...r.querySelectorAll(s)];
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
const lerp = (a, b, t) => a + (b - a) * t;
const el = (tag, cls, text) => {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text != null) e.textContent = text;
  return e;
};
const reduced = matchMedia('(prefers-reduced-motion: reduce)');
const post = (m) => window.chrome?.webview?.postMessage(m);
addEventListener('error', (e) => post({ cmd: 'error', text: `${e.message} (${(e.filename || '').split('/').pop().split('?')[0]}:${e.lineno})` }));
addEventListener('unhandledrejection', (e) => post({ cmd: 'error', text: String(e.reason?.stack || e.reason) }));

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

const Surface = (() => {
  const query = new URLSearchParams(location.search);
  const kind = query.get('kind') === 'mini' ? 'mini' : 'island', id = query.get('look') || '';
  const [W, H] = kind === 'mini' ? [440, 380] : [520, 210];
  const stamp = document.currentScript?.src.split('?')[1] || '';
  post({ cmd: 'hello' }); // the app answers with the song, the state and the place

  // ---------- the song and the sound, from the app ----------
  const BLANK = 'data:image/svg+xml,' + encodeURIComponent('<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 8 8"><rect width="8" height="8" fill="#2a2a33"/></svg>');
  const s = { playing: false, pos: 0, dur: 0, liked: false, volume: 1, line: '', nextLine: '' };
  let t = { key: '', title: '', artist: '', art: BLANK, dur: 0, accent: '#cfd2dc' }, near = {};
  const a = { bands: new Float32Array(32), bass: 0, mid: 0, high: 0, level: 0, pulse: 0, beat: false };
  const want = new Float32Array(32);
  let kick = false, inPulse = 0, lastIn = -1e9;

  // ---------- what a look gets: the gallery's helpers ----------
  const ICONS = {
    play: 'M7 4.5v15a1 1 0 0 0 1.5.86l12.2-7.5a1 1 0 0 0 0-1.72L8.5 3.64A1 1 0 0 0 7 4.5z',
    pause: 'M6 4h4v16H6zM14 4h4v16h-4z',
    prev: 'M5 5h2.4v14H5zM19 5.9v12.2a.9.9 0 0 1-1.4.75L9 12.75a.9.9 0 0 1 0-1.5l8.6-6.1a.9.9 0 0 1 1.4.75z',
    next: 'M16.6 5H19v14h-2.4zM5 5.9v12.2a.9.9 0 0 0 1.4.75L15 12.75a.9.9 0 0 0 0-1.5L6.4 5.15A.9.9 0 0 0 5 5.9z',
    heart: 'M12 20.3 4.2 12.6a5 5 0 0 1 7.1-7.1l.7.7.7-.7a5 5 0 0 1 7.1 7.1z',
    volume: 'M4 9v6h4l5 4.5v-15L8 9zM16 8.2a5 5 0 0 1 0 7.6M18.4 5.6a8.6 8.6 0 0 1 0 12.8',
    stage: 'M4 9V5a1 1 0 0 1 1-1h4M15 4h4a1 1 0 0 1 1 1v4M20 15v4a1 1 0 0 1-1 1h-4M9 20H5a1 1 0 0 1-1-1v-4',
    close: 'M6 6l12 12M18 6 6 18',
  };
  function icon(name) {
    const ns = 'http://www.w3.org/2000/svg', i = document.createElementNS(ns, 'svg'), p = document.createElementNS(ns, 'path');
    i.setAttribute('viewBox', '0 0 24 24');
    i.setAttribute('aria-hidden', 'true');
    // `ic-` keeps a look's own `.play { … }` for the button from also landing on the picture inside it.
    i.setAttribute('class', `i ic-${name}${['heart', 'volume', 'pause'].includes(name) ? ` ${name}` : ''}`);
    p.setAttribute('d', ICONS[name]);
    i.append(p);
    return i;
  }
  const fmt = (x) => `${Math.floor(x / 60)}:${String(Math.floor(x % 60)).padStart(2, '0')}`;
  const act = {
    play() { s.playing = !s.playing; post({ cmd: 'play' }); refresh(); },
    next() { post({ cmd: 'next' }); },
    prev() { post({ cmd: 'prev' }); },
    go(k) { if (k !== 0) post({ cmd: k > 0 ? 'next' : 'prev' }); },
    like() { s.liked = !s.liked; post({ cmd: 'like' }); refresh(); },
    seek(f) { f = clamp(f, 0, 1); s.pos = f * s.dur; post({ cmd: 'seek', f }); refresh(); },
    volume(v) { s.volume = clamp(v, 0, 1); post({ cmd: 'volume', v: s.volume }); refresh(); },
    stage() { post({ cmd: 'stage' }); }, // the app brings the stage back
    close() { post({ cmd: 'close' }); }, // and hides the mini player
  };
  const NAMES = { play: 'Грати або пауза', prev: 'Попередній трек', next: 'Наступний трек', like: 'Подобається', stage: 'Відкрити сцену', close: 'Закрити' };

  // The app has no list of songs here: the neighbours are the current song unless the app sends them.
  const app = {
    s, a, el, icon, fmt, ...act,
    get t() { return t; },
    get items() { return [t]; },
    at: (k) => (k ? near[k > 0 ? 1 : -1] : null) || t,
    // A real button with a name and an icon: btn('play'), btn('next'), btn('like')… The play one swaps its icon itself.
    btn(what, cls = '') {
      const b = el('button', `b ${what} ${cls}`.trim());
      b.type = 'button';
      b.setAttribute('aria-label', NAMES[what]);
      b.append(...(what === 'play' ? [icon('play'), icon('pause')] : [icon(what === 'like' ? 'heart' : what)]));
      b.addEventListener('click', (e) => { e.stopPropagation(); act[what](); });
      return b;
    },
    // Something to drag for seek or volume: your element, made into a slider with a keyboard. `get` reads, `set` writes 0..1.
    // `from(e, rect)` turns a pointer into 0..1 (left to right unless you say otherwise).
    drag(node, { name = 'Перемотування', get = () => s.pos / s.dur, set = act.seek, from = (e, r) => (e.clientX - r.left) / r.width } = {}) {
      node.tabIndex = 0;
      node.setAttribute('role', 'slider');
      node.setAttribute('aria-label', name);
      node.setAttribute('aria-valuemin', 0);
      node.setAttribute('aria-valuemax', 100);
      node.style.touchAction = 'none';
      node.style.cursor = 'pointer';
      const move = (e) => set(clamp(from(e, node.getBoundingClientRect()), 0, 1));
      node.addEventListener('pointerdown', (e) => { e.stopPropagation(); node.setPointerCapture(e.pointerId); move(e); });
      node.addEventListener('pointermove', (e) => { if (node.hasPointerCapture(e.pointerId)) move(e); });
      node.addEventListener('keydown', (e) => {
        const d = { ArrowRight: .03, ArrowUp: .03, ArrowLeft: -.03, ArrowDown: -.03 }[e.key];
        if (d) { e.preventDefault(); e.stopPropagation(); set(clamp(get() + d, 0, 1)); }
      });
      node.sync = () => node.setAttribute('aria-valuenow', Math.round(get() * 100));
      node.sync();
      return node;
    },
    // The same for the volume.
    vol: (node, from) => app.drag(node, { name: 'Гучність', get: () => s.volume, set: act.volume, ...(from ? { from } : {}) }),
  };
  // Two looks of the stage read the gallery's player; the same answers here.
  globalThis.Gallery = { app, state: s };
  const BASE = `*{box-sizing:border-box}:host{display:block;color:#f7f7fa;font:13px/1.35 "Segoe UI Variable Text","Segoe UI",system-ui,sans-serif;
--f-show:"Segoe UI Variable Display","Segoe UI",system-ui,sans-serif;--f-cond:Bahnschrift,"Segoe UI",sans-serif;--f-book:Sitka,"Sitka Text",Georgia,serif;--f-mono:Consolas,monospace;--f-hand:"Segoe Print","Ink Free",cursive;
--sh-low:0 1px 1px rgba(0,0,0,.3),0 2px 5px rgba(0,0,0,.24);--sh-mid:0 1px 1px rgba(0,0,0,.3),0 4px 9px rgba(0,0,0,.24),0 16px 34px rgba(0,0,0,.3);--sh-high:0 2px 3px rgba(0,0,0,.3),0 10px 20px rgba(0,0,0,.26),0 34px 70px rgba(0,0,0,.42);user-select:none;-webkit-user-select:none}
button{all:unset;box-sizing:border-box;display:grid;place-items:center;cursor:pointer;flex:none}:focus-visible{outline:2px solid #fff;outline-offset:2px}
svg.i{width:16px;height:16px;fill:currentColor;display:block}svg.ic-heart,svg.ic-volume,svg.ic-stage,svg.ic-close{fill:none;stroke:currentColor;stroke-width:1.9;stroke-linecap:round;stroke-linejoin:round}
button{transition:scale .13s ease-out}button:active{scale:.94}button svg.i{transition:scale .16s ease-out}button:hover svg.i{scale:1.12}
button.play svg.ic-play{display:none}.paused button.play svg.ic-play{display:block}.paused button.play svg.ic-pause{display:none}.liked button.like svg{fill:var(--accent);stroke:var(--accent)}
.one{white-space:nowrap;overflow:hidden;text-overflow:ellipsis;min-width:0}img{display:block}`;

  const CSS = {
    island: `.face{position:absolute;left:0;right:0;top:8px;display:flex;justify-content:var(--side,center);align-items:flex-start;padding:0 8px;pointer-events:none}.face>*{pointer-events:auto}`,
    mini: `.face{position:absolute;inset:0;display:grid;place-items:center}`,
  };

  // ---------- loading the look ----------
  const loaded = new Map();
  function script(file) {
    if (!loaded.has(file)) loaded.set(file, new Promise((ok, fail) => {
      const tag = el('script');
      tag.dataset.v = /-s(\d)-/.exec(file)?.[1] || 1;
      tag.onload = ok;
      tag.onerror = () => fail(new Error(`No look file ${file}`));
      tag.src = `looks/${file}.js${stamp ? '?' + stamp : ''}`;
      document.head.append(tag);
    }));
    return loaded.get(file);
  }
  async function need(which) {
    await script('kit'); // the materials: --tx-metal, --tx-paper…
    const file = which.replace(/-\d+$/, '');
    // Claude's files share parts (claudeKit, claudeBits) that the earlier ones add: they load in the gallery's order.
    const order = ['claude-carousel', 'claude-island', 'claude-mini', 'claude-music', 'claude-s2-carousel', 'claude-s2-island',
      'claude-s2-mini', 'claude-s2-music', 'claude-s3-carousel', 'claude-s3-island', 'claude-s3-mini'];
    for (const dep of order.slice(0, Math.max(0, order.indexOf(file)))) await script(dep);
    await script(file);
    const look = Looks.all.get(which);
    if (!look) throw new Error(`No look ${which}`);
    if (look.kind !== kind) throw new Error(`${which} is not a ${kind}`);
    return look;
  }

  // ---------- the look on the page ----------
  const host = el('div'), root = host.attachShadow({ mode: 'open' }), style = el('style'), face = el('div', 'face');
  host.style.cssText = `position:absolute;left:0;top:0;width:${W}px;height:${H}px`;
  let look = null, api = {}, dead = false, open = false, timer = 0, held = -1e9, peekUntil = 0, shown = true, outside = false;
  function guard(f) {
    if (dead) return;
    try { return f(); } catch (e) {
      dead = true;
      post({ cmd: 'failed', text: `${id}: ${e.stack || e}` });
    }
  }
  function theme() {
    document.documentElement.style.setProperty('--accent', t.accent);
    document.documentElement.style.setProperty('--art', `url("${t.art}")`);
  }
  function refresh(moved = true) {
    if (!look) return;
    face.classList.toggle('paused', !s.playing);
    face.classList.toggle('liked', !!s.liked);
    guard(() => api.state?.(s, t));
    for (const n of $$('[role=slider]', face)) n.sync?.();
    if (moved) wake(); // the clock alone moves nothing that needs frames
  }

  // The island opens under the pointer, and for a moment on a new song; the mini player is always open.
  function setOpen(on) {
    if (kind !== 'island' || on === open) return;
    open = on;
    face.classList.toggle('open', on);
    guard(() => api.open?.(on));
    refresh();
    reshape(700, on);
  }
  function soon(ms = 650) {
    clearTimeout(timer);
    timer = setTimeout(() => {
      if ((!outside && face.matches(':hover')) || $(':focus-visible', face)) return;
      const left = peekUntil - performance.now();
      if (left > 0) soon(left + 30);
      else setOpen(false);
    }, ms);
  }
  function peek() {
    if (kind !== 'island' || !look) return;
    peekUntil = performance.now() + 3500;
    setOpen(true);
    soon(3530);
  }
  function wire() {
    if (kind === 'island') {
      face.addEventListener('pointerover', () => { outside = false; held = performance.now(); clearTimeout(timer); setOpen(true); });
      face.addEventListener('pointerleave', () => soon());
      face.addEventListener('pointerout', () => soon());
      face.addEventListener('focusin', (e) => { if (e.target.matches(':focus-visible')) { held = performance.now(); setOpen(true); } });
      face.addEventListener('focusout', () => soon());
      // A double click on the island itself (not on a button or a slider) brings the stage back.
      face.addEventListener('dblclick', (e) => { if (!e.composedPath().some((n) => n.matches?.('button,[role=slider]'))) act.stage(); });
    }
    face.addEventListener('contextmenu', (e) => { e.preventDefault(); post({ cmd: 'menu' }); });
  }

  // ---------- the window's outline (the island) ----------
  // The app cuts its window to what the island draws, shadows included, so that clicks beside it go through.
  let sentShape = '', shapeTimer = 0;
  // How far an element's own shadows reach past its box: [left, top, right, bottom].
  function reach(cs) {
    const e = [0, 0, 0, 0];
    const add = (x, y, blur, spread) => {
      e[0] = Math.max(e[0], blur + spread - x); e[1] = Math.max(e[1], blur + spread - y);
      e[2] = Math.max(e[2], blur + spread + x); e[3] = Math.max(e[3], blur + spread + y);
    };
    const px = (text) => (text.replace(/[a-z-]+\([^()]*\)/gi, '').match(/-?[\d.]+px/g) || []).map(parseFloat);
    for (const part of (cs.boxShadow || '').split(/,(?![^(]*\))/)) {
      if (part.includes('inset')) continue;
      const n = px(part);
      if (n.length >= 2) add(n[0], n[1], n[2] || 0, n[3] || 0);
    }
    const f = cs.filter || '';
    for (let i = f.indexOf('drop-shadow('); i >= 0; i = f.indexOf('drop-shadow(', i + 1)) {
      let depth = 0, j = i + 11;
      for (; j < f.length; j++) { if (f[j] === '(') depth++; else if (f[j] === ')' && --depth === 0) break; }
      const n = px(f.slice(i + 12, j));
      if (n.length >= 2) add(n[0], n[1], (n[2] || 0) * 1.5, 0);
    }
    const blur = /blur\(([\d.]+)px\)/.exec(f);
    if (blur) add(0, 0, +blur[1] * 2, 0);
    return e;
  }
  function shape() {
    if (kind !== 'island' || !look || dead) return;
    let x0 = Infinity, y0 = Infinity, x1 = -Infinity, y1 = -Infinity;
    const gone = new Map(); // an element under a clear or hidden one draws nothing
    const hidden = (n) => {
      if (!n || n === face) return false;
      if (gone.has(n)) return gone.get(n);
      const cs = getComputedStyle(n), out = cs.display === 'none' || +cs.opacity === 0 || hidden(n.parentElement);
      gone.set(n, out);
      return out;
    };
    for (const n of face.querySelectorAll('*')) {
      const r = n.getBoundingClientRect();
      if (r.width < 1 || r.height < 1 || hidden(n)) continue;
      const cs = getComputedStyle(n);
      if (cs.visibility === 'hidden') continue;
      const [l, t, rr, b] = reach(cs);
      x0 = Math.min(x0, r.left - l); y0 = Math.min(y0, r.top - t); x1 = Math.max(x1, r.right + rr); y1 = Math.max(y1, r.bottom + b);
    }
    if (!(x1 > x0)) return;
    const x = clamp(Math.floor(x0 - 2), 0, W), y = clamp(Math.floor(y0 - 2), 0, H);
    const box = { x, y, w: clamp(Math.ceil(x1 + 2), 0, W) - x, h: clamp(Math.ceil(y1 + 2), 0, H) - y };
    const key = JSON.stringify(box);
    if (key !== sentShape) { sentShape = key; post({ cmd: 'shape', ...box }); }
  }
  // The whole box while the island opens: it must not be cut while it grows. Its real outline follows when it settles.
  function reshape(ms, whole) {
    clearTimeout(shapeTimer);
    if (whole && kind === 'island') { sentShape = ''; post({ cmd: 'shape', x: 0, y: 0, w: W, h: H }); }
    shapeTimer = setTimeout(shape, ms);
  }

  // ---------- the sound and the frames ----------
  // Frames run while something moves: while the music plays, and for a while after any change so a look can settle.
  // At most 30 a second, like the plain island's bars: on a 144 Hz screen a look would otherwise be drawn 144 times.
  const STEP = 1000 / 30;
  let raf = 0, wait = 0, last = 0, busyUntil = 0;
  function wake(ms = 2500) {
    busyUntil = Math.max(busyUntil, performance.now() + ms);
    if (!raf && !wait && shown && look && !dead) { last = 0; raf = requestAnimationFrame(loop); }
  }
  function later(now) {
    const left = STEP - (performance.now() - now) - 2;
    if (left > 4) wait = setTimeout(() => { wait = 0; raf = requestAnimationFrame(loop); }, left);
    else raf = requestAnimationFrame(loop);
  }
  function hear(dt) {
    a.beat = false;
    if (performance.now() - lastIn > 400) want.fill(0);
    const up = 1 - Math.exp(-dt * 24), down = 1 - Math.exp(-dt * 7);
    for (let i = 0; i < 32; i++) a.bands[i] += (want[i] - a.bands[i]) * (want[i] > a.bands[i] ? up : down);
    if (kick) { kick = false; a.beat = true; a.pulse = 1; }
    a.pulse *= Math.exp(-dt * 6);
    const avg = (from, to) => { let x = 0; for (let i = from; i < to; i++) x += a.bands[i]; return x / (to - from); };
    a.bass = avg(0, 4); a.mid = avg(5, 18); a.high = avg(19, 32); a.level = avg(0, 32);
  }
  function loop(now) {
    raf = 0;
    const dt = Math.min(.08, (now - (last || now)) / 1000);
    last = now;
    hear(dt);
    guard(() => api.frame?.(a, now / 1000, dt));
    if (shown && !dead && (s.playing || a.level > .003 || now < busyUntil)) later(now);
  }

  // ---------- from the app ----------
  window.chrome?.webview?.addEventListener('message', (e) => {
    const m = e.data || {};
    if (m.type === 'audio') {
      const b = m.bands || [];
      for (let i = 0; i < 32; i++) want[i] = clamp(+b[i] || 0, 0, 1);
      const p = +m.pulse || 0;
      if (p > .55 && p > inPulse + .2) kick = true;
      inPulse = p;
      lastIn = performance.now();
      if (!raf && !wait) wake(600);
    } else if (m.type === 'track') {
      t = { key: String(m.key || ''), title: String(m.title || ''), artist: String(m.artist || ''), art: m.art || BLANK, dur: +m.dur || 0, accent: /^#[0-9a-f]{6}$/i.test(m.accent) ? m.accent : '#cfd2dc' };
      theme();
      refresh();
      if (!open) reshape(200);
    } else if (m.type === 'state') {
      const was = `${s.playing} ${s.liked} ${s.volume} ${s.line}`;
      for (const k of ['playing', 'liked']) if (k in m) s[k] = !!m[k];
      for (const k of ['pos', 'dur', 'volume']) if (Number.isFinite(+m[k])) s[k] = +m[k];
      for (const k of ['line', 'nextLine']) if (k in m) s[k] = String(m[k] || '');
      refresh(was !== `${s.playing} ${s.liked} ${s.volume} ${s.line}`);
    } else if (m.type === 'near') {
      near = { [-1]: m.prev || null, 1: m.next || null };
      refresh();
    } else if (m.type === 'peek') peek();
    else if (m.type === 'open') { peekUntil = 0; setOpen(!!m.on); }
    else if (m.type === 'place') { face.style.setProperty('--side', { left: 'flex-start', right: 'flex-end' }[m.where] || 'center'); reshape(open ? 700 : 60); }
    else if (m.type === 'visible') { shown = !!m.on; if (shown) wake(); }
    else if (m.type === 'leave') { outside = true; soon(); } // the pointer left the window
  });

  (async () => {
    try {
      look = await need(id);
      style.textContent = BASE + CSS[kind] + (look.css || '');
      root.append(style, face);
      document.body.append(host);
      api = look.mount(face, app) || {};
      wire();
      theme();
      refresh();
      reshape(120);
      document.fonts?.ready.then(() => reshape(60));
      post({ cmd: 'ready', id });
    } catch (e) {
      dead = true;
      post({ cmd: 'failed', text: `${id}: ${e.stack || e}` });
    }
  })();
  return { get look() { return look; }, app };
})();
