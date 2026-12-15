'use strict';
// Only what does something is shown: on protected sound just the speed, and a detail (room size, echo time…) only
// while its effect is on.
// Sound effects on the stage: ready presets, a 10-band equalizer, reverb, speed, echo and 8D.
// The settings live in the app; the panel asks for them and sends back what the owner changes.

const Fx = (() => {
  const PRESETS = ['off', 'nightcore', 'slowed', '8d', 'bass', 'echo', 'underwater', 'radio', 'karaoke'];
  const WORKS_PROTECTED = ['off', 'nightcore', 'slowed']; // the rest has to read the sound
  const HZ = ['31', '62', '125', '250', '500', '1k', '2k', '4k', '8k', '16k'];
  const box = $('#fx');
  let F = { on: false, preset: 'off', eq: HZ.map(() => 0), reverb: 0, speed: 1, echo: 0, eightD: false, limited: false,
    room: 0.7, echoMs: 320, eightDRate: 0.125, muffle: 0, thin: 0, warmth: 0, width: 1, karaoke: false, keepPitch: false };
  let refresh = () => { };

  const send = (set) => post({ cmd: 'fx', set });

  function slider(min, max, step, onInput) {
    const r = el('input');
    Object.assign(r, { type: 'range', min, max, step });
    r.oninput = () => onInput(Number(r.value));
    return r;
  }

  // The equalizer as one wave: a smooth line through the ten bands. Drag across it to shape it,
  // double-click a point to flatten it, or move a focused point with the arrow keys.
  const W_ = 288, H_ = 124, PAD = 10, BASE = 104;
  const xOf = (i) => PAD + i * (W_ - 2 * PAD) / (HZ.length - 1);
  const yOf = (db) => PAD + (12 - db) / 24 * (BASE - 2 * PAD);
  const svg = (tag, attrs) => {
    const n = document.createElementNS('http://www.w3.org/2000/svg', tag);
    for (const [k, v] of Object.entries(attrs)) n.setAttribute(k, v);
    return n;
  };
  function path(p) { // Catmull-Rom as Béziers
    let d = `M${p[0][0]} ${p[0][1]}`;
    for (let i = 0; i < p.length - 1; i++) {
      const a = p[i - 1] ?? p[i], b = p[i], c = p[i + 1], e = p[i + 2] ?? c;
      d += `C${b[0] + (c[0] - a[0]) / 6} ${b[1] + (c[1] - a[1]) / 6} ${c[0] - (e[0] - b[0]) / 6} ${c[1] - (e[1] - b[1]) / 6} ${c[0]} ${c[1]}`;
    }
    return d;
  }
  function wave() {
    const root = svg('svg', { class: 'eqwave', viewBox: `0 0 ${W_} ${H_}`, role: 'group', 'aria-label': W.fxEq });
    const zero = svg('line', { class: 'zero', x1: PAD, x2: W_ - PAD, y1: yOf(0), y2: yOf(0) });
    const area = svg('path', { class: 'area' }), line = svg('path', { class: 'line' });
    root.append(zero, area, line);
    const set = (i, db) => {
      if (!F.on) F.eq = HZ.map(() => 0);
      F.on = true;
      F.eq[i] = Math.round(Math.max(-12, Math.min(12, db)) * 2) / 2;
      root.paint();
      send({ eq: F.eq });
    };
    const dots = HZ.map((hz, i) => {
      const dot = svg('circle', { r: 4.5, cx: xOf(i), tabindex: 0, role: 'slider', 'aria-label': hz + ' Hz', 'aria-valuemin': -12, 'aria-valuemax': 12 });
      dot.onkeydown = (e) => {
        const step = { ArrowUp: 1, ArrowDown: -1 }[e.key];
        if (!step) return;
        e.preventDefault(); e.stopPropagation();
        set(i, (F.on ? F.eq[i] : 0) + step);
      };
      dot.ondblclick = () => set(i, 0);
      const label = svg('text', { x: xOf(i), y: H_ - 4 });
      label.textContent = hz;
      root.append(dot, label);
      return dot;
    });
    let drawing = false;
    const drag = (e) => {
      const r = root.getBoundingClientRect();
      const x = (e.clientX - r.left) * W_ / r.width, y = (e.clientY - r.top) * H_ / r.height;
      const i = Math.max(0, Math.min(HZ.length - 1, Math.round((x - PAD) / (W_ - 2 * PAD) * (HZ.length - 1))));
      set(i, 12 - (y - PAD) / (BASE - 2 * PAD) * 24);
    };
    root.onpointerdown = (e) => { if (e.detail > 1) return; drawing = true; root.setPointerCapture(e.pointerId); drag(e); e.preventDefault(); };
    root.onpointermove = (e) => { if (drawing) drag(e); };
    root.onpointerup = root.onpointercancel = () => { drawing = false; };
    root.paint = () => {
      const p = HZ.map((_, i) => [xOf(i), yOf(F.on ? F.eq[i] : 0)]);
      line.setAttribute('d', path(p));
      area.setAttribute('d', `${path(p)}L${xOf(HZ.length - 1)} ${BASE}L${xOf(0)} ${BASE}Z`);
      dots.forEach((d, i) => { d.setAttribute('cy', p[i][1]); d.setAttribute('aria-valuenow', F.on ? F.eq[i] : 0); });
    };
    return root;
  }

  function draw() {
    box.replaceChildren(el('h3', '', W.fx));
    const chips = el('div', 'chips');
    const chipFor = PRESETS.map((p) => {
      const b = el('button', 'pill', W.fxNames[p]);
      b.onclick = () => post({ cmd: 'fx', preset: p });
      chips.append(b);
      return [p, b];
    });
    const note = el('p', 'note', W.fxLimited);

    const eq = wave(), eqTitle = el('h3', '', W.fxEq);

    const row = (text, key, min, max, step, format, shown = () => !F.limited) => {
      const line = el('label', 'field'), value = el('i');
      const r = slider(min, max, step, (v) => { F[key] = v; value.textContent = format(v); send({ [key]: v }); });
      const right = el('div', 'amount');
      right.append(r, value);
      line.append(el('span', '', text), right);
      const sync = () => { if (document.activeElement !== r) r.value = F[key]; value.textContent = format(F[key]); fill(); line.hidden = !shown(); };
      const fill = () => r.style.setProperty('--v', `${(r.value - min) / (max - min) * 100}%`);
      r.addEventListener('input', fill);
      return [line, sync];
    };
    const percent = (v) => `${Math.round(v * 100)}%`;
    const rows = [
      row(W.fxReverb, 'reverb', 0, 1, 0.01, percent),
      row(W.fxRoom, 'room', 0, 1, 0.01, percent, () => !F.limited && F.on && F.reverb > 0),
      row(W.fxEcho, 'echo', 0, 1, 0.01, percent),
      row(W.fxEchoMs, 'echoMs', 80, 900, 10, (v) => `${Math.round(v)} ms`, () => !F.limited && F.on && F.echo > 0),
      row(W.fxMuffle, 'muffle', 0, 1, 0.01, percent),
      row(W.fxThin, 'thin', 0, 1, 0.01, percent),
      row(W.fxWarmth, 'warmth', 0, 1, 0.01, percent),
      row(W.fxWidth, 'width', 0, 2, 0.05, percent),
    ];

    const toggle = (text, key, shown = () => !F.limited) => {
      const c = el('input', 'switch'), line = el('label', 'field');
      c.type = 'checkbox';
      c.onchange = () => { F[key] = c.checked; send({ [key]: c.checked }); };
      line.append(el('span', '', text), c);
      return [line, () => { c.checked = (key === 'keepPitch' || F.on) && !!F[key]; line.hidden = !shown(); }];
    };
    const speed = [
      row(W.fxSpeed, 'speed', 0.5, 1.5, 0.01, (v) => `${v.toFixed(2)}×`, () => true),
      toggle(W.fxKeepPitch, 'keepPitch', () => F.on && F.speed !== 1),
    ];
    const last = [
      toggle(W.fx8d, 'eightD'),
      row(W.fxTurn, 'eightDRate', 0.03, 0.5, 0.005, (v) => `${(1 / v).toFixed(0)} s`, () => !F.limited && F.on && F.eightD),
      toggle(W.fxKaraoke, 'karaoke'),
    ];
    const controls = [...speed, ...rows, ...last];

    box.append(chips, note, eqTitle, eq, ...controls.map((c) => c[0]));

    refresh = () => {
      for (const [p, b] of chipFor) {
        b.classList.toggle('main', F.on ? F.preset === p : p === 'off');
        b.hidden = F.limited && !WORKS_PROTECTED.includes(p);
        if (p === 'slowed') b.textContent = F.limited ? 'Slowed' : W.fxNames[p];
      }
      note.hidden = !F.limited;
      eqTitle.hidden = F.limited;
      eq.style.display = F.limited ? 'none' : ''; // an SVG has no "hidden" property
      eq.paint();
      for (const [, sync] of controls) sync();
    };
    refresh();
  }

  const mark = () => $('[data-act=fx]').classList.toggle('on', F.on);

  return {
    get open() { return !box.hidden; },
    toggle(on = box.hidden) {
      if (on) { Look.close(); draw(); post({ cmd: 'fx' }); }
      box.hidden = !on;
      $('[data-act=fx]').setAttribute('aria-expanded', on);
    },
    close() { this.toggle(false); },
    set(m) { F = { ...F, ...m, eq: [...(m.eq ?? F.eq)] }; mark(); if (!box.hidden) refresh(); },
    state(on, limited) {
      if (on === F.on && limited === F.limited) return;
      F.on = on; F.limited = limited; mark(); if (!box.hidden) refresh();
    },
  };
})();
