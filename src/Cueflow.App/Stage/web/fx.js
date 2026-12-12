'use strict';
// Sound effects on the stage: ready presets, a 10-band equalizer, reverb, speed, echo and 8D.
// The settings live in the app; the panel asks for them and sends back what the owner changes.

const Fx = (() => {
  const PRESETS = ['off', 'nightcore', 'slowed', '8d', 'bass', 'echo'];
  const HZ = ['31', '62', '125', '250', '500', '1k', '2k', '4k', '8k', '16k'];
  const box = $('#fx');
  let F = { on: false, preset: 'off', eq: HZ.map(() => 0), reverb: 0, speed: 1, echo: 0, eightD: false, limited: false };
  let refresh = () => { };

  const send = (set) => post({ cmd: 'fx', set });

  function slider(min, max, step, onInput) {
    const r = el('input');
    Object.assign(r, { type: 'range', min, max, step });
    r.oninput = () => onInput(Number(r.value));
    return r;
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

    const eq = el('div', 'eq10');
    const bands = HZ.map((hz, i) => {
      const r = slider(-12, 12, 0.5, (v) => { F.eq[i] = v; send({ eq: F.eq }); });
      r.setAttribute('aria-label', hz + ' Hz');
      r.ondblclick = () => { r.value = 0; r.oninput(); };
      const col = el('label');
      col.append(r, el('span', '', hz));
      eq.append(col);
      return r;
    });

    const row = (text, key, min, max, step, format) => {
      const line = el('label', 'field'), value = el('i');
      const r = slider(min, max, step, (v) => { F[key] = v; value.textContent = format(v); send({ [key]: v }); });
      const right = el('div', 'amount');
      right.append(r, value);
      line.append(el('span', '', text), right);
      const sync = () => { if (document.activeElement !== r) r.value = F[key]; value.textContent = format(F[key]); fill(); };
      const fill = () => r.style.setProperty('--v', `${(r.value - min) / (max - min) * 100}%`);
      r.addEventListener('input', fill);
      return [line, sync];
    };
    const percent = (v) => `${Math.round(v * 100)}%`;
    const rows = [
      row(W.fxReverb, 'reverb', 0, 1, 0.01, percent),
      row(W.fxSpeed, 'speed', 0.5, 1.5, 0.01, (v) => `${v.toFixed(2)}×`),
      row(W.fxEcho, 'echo', 0, 1, 0.01, percent),
    ];

    const eight = el('input', 'switch');
    eight.type = 'checkbox';
    eight.onchange = () => send({ eightD: eight.checked });
    const eightLine = el('label', 'field');
    eightLine.append(el('span', '', W.fx8d), eight);

    box.append(chips, note, el('h3', '', W.fxEq), eq, ...rows.map((r) => r[0]), eightLine);

    refresh = () => {
      for (const [p, b] of chipFor) b.classList.toggle('main', F.on ? F.preset === p : p === 'off');
      note.hidden = !F.limited;
      bands.forEach((r, i) => { if (document.activeElement !== r) r.value = F.on ? F.eq[i] : 0; });
      for (const [, sync] of rows) sync();
      eight.checked = F.on && F.eightD;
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
