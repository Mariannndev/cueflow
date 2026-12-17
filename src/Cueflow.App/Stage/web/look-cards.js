'use strict';

Object.assign(Words.uk, { lookTabs: { lyrics: 'Текст', layout: 'Сцена', viz: 'Ефекти' },
  pageBack: 'Попередня сторінка', pageNext: 'Наступна сторінка', sample: 'Музика', shortViz: { ring: 'Кільце', bars: 'Стовпчики' } });
Object.assign(Words.en, { lookTabs: { lyrics: 'Lyrics', layout: 'Layout', viz: 'Effects' },
  pageBack: 'Previous page', pageNext: 'Next page', sample: 'Music', shortViz: { ring: 'Ring', bars: 'Bars' } });

// Each module owns the values and the change handlers. The galleries are a view of its controls.
const LookCards = (() => {
  const icons = { backdrop: 'image', clock: 'clock', lyrics: 'text', viz: 'stats',
    layout: 'deck', player: 'play', stickers: 'scissors', island: 'island' };

  function heading(id, title) {
    const h = el('h3', '', title);
    h.dataset.section = id;
    return h;
  }
  function range(field, unit = '%') {
    const r = $('input', field), value = el('span');
    field.className = 'glow-range';
    const sync = () => { value.textContent = r.value + unit; r.setAttribute('aria-valuetext', value.textContent); };
    r.addEventListener('input', sync);
    sync();
    field.append(value);
    return field;
  }

  // A part's own settings. `defs` is { key: [min, max, step, start, unit] }, or { key: true / false } for a switch;
  // `fit` makes whatever was saved safe to use.
  function fit(defs, saved) {
    return Object.fromEntries(Object.entries(defs).map(([key, d]) => {
      const v = saved?.[key];
      return [key, typeof d === 'boolean' ? (typeof v === 'boolean' ? v : d) : Number.isFinite(v) ? clamp(v, d[0], d[1]) : d[3]];
    }));
  }
  // The same settings as sliders and switches under a title with Reset; `change` gets { key: value }.
  // `groups` is { key: heading }: the heading stands before that setting.
  function sliders(title, defs, names, values, change, groups = {}) {
    const box = el('section', 'glow-options'), head = el('div', 'glow-title'), reset = el('button', '', W.glowReset);
    reset.type = 'button';
    head.append(el('span', '', title), reset);
    box.append(head);
    const back = Object.entries(defs).map(([key, d]) => {
      if (groups[key]) box.append(el('div', 'glow-sub', groups[key]));
      const line = el('label'), r = el('input');
      r.dataset.set = key;
      if (typeof d === 'boolean') {
        line.className = 'glow-check';
        r.type = 'checkbox';
        r.className = 'switch';
        r.checked = values[key];
        r.onchange = () => change({ [key]: r.checked });
        line.append(el('span', '', names[key]), r);
        box.append(line);
        return () => { r.checked = d; change({ [key]: d }); };
      }
      const [min, max, step, start, unit] = d;
      Object.assign(r, { type: 'range', min, max, step });
      r.value = values[key];
      paint(r);
      r.oninput = () => { paint(r); change({ [key]: +r.value }); };
      line.append(el('span', '', names[key]), r);
      box.append(range(line, unit));
      return () => { r.value = start; r.dispatchEvent(new Event('input')); };
    });
    reset.onclick = () => { for (const restore of back) restore(); };
    return box;
  }

  function sample(kind, key) {
    if (Picks.has(key)) return Picks.sample(key);
    const preview = el('span', 'look-sample');
    preview.setAttribute('aria-hidden', 'true');
    if (kind.endsWith('Font')) {
      const f = FONTS[key];
      preview.textContent = kind === 'clockFont' ? '21:49' : W.sample;
      preview.style.fontFamily = f[1];
      preview.style.fontWeight = f[3] || (key === 'slim' ? 300 : 400);
    } else if (kind === 'style') {
      const word = el('b');
      for (const [i, ch] of [...W.sample].entries()) {
        const letter = el('span', '', ch);
        letter.style.setProperty('--i', i);
        word.append(letter);
      }
      preview.append(word);
    } else if (kind === 'backdrop') {
      if (key === 'clip') preview.append(icon('i-play'));
      if (key === 'cover') preview.append(el('i'));
    } else if (kind === 'player') {
      const bar = el('i');
      bar.append(icon('i-next'), icon('i-play'), icon('i-next'));
      preview.append(bar);
    } else if (kind === 'viz') {
      if (key === 'bars') for (const h of [6,11,16,10,18,23,13,6,16,9,4]) {
        const line = el('i'); line.style.height = h + 'px'; preview.append(line);
      }
      else if (key === 'wave') preview.append(icon('i-wave'));
      else if (key === 'off') preview.append(el('b', '', '—'));
      else preview.append(el('i'));
    } else {
      const scene = el('span', 'look-scene');
      if (kind === 'deck') scene.append(el('i'), el('i'), el('i'));
      else if (kind === 'clock') scene.append(el('b', '', '21:49'));
      else if (kind === 'island') scene.append(el('b'));
      else if (key === 'off') scene.append(el('span', '', '—'));
      else scene.append(el('i'), el('b'));
      preview.append(scene);
    }
    return preview;
  }

  function gallery(select) {
    const field = select.closest('.field'), name = field.firstChild.textContent;
    const kind = select.dataset.gallery, options = [...select.options];
    const group = el('div', 'look-group'), header = el('div', 'look-subhead'), grid = el('div', 'look-grid');
    group.dataset.group = kind;
    grid.setAttribute('role', 'group');
    grid.setAttribute('aria-label', name);
    header.append(el('span', '', name));
    const perPage = options.length > 9 ? 6 : options.length;
    const pages = Math.ceil(options.length / perPage);
    let page = Math.max(0, Math.floor(select.selectedIndex / perPage));
    const counter = el('span', 'look-count');
    if (pages > 1) {
      const turn = d => { page = (page + pages + d) % pages; draw(); };
      header.append(iconButton('i-back', W.pageBack, () => turn(-1)), counter,
        iconButton('i-back', W.pageNext, () => turn(1), 'icon forward'));
    }
    function sync() {
      for (const b of grid.children) {
        b.setAttribute('aria-pressed', b.dataset.option === select.value);
        b.disabled = select.disabled;
      }
    }
    function draw() {
      counter.textContent = (page + 1) + ' / ' + pages;
      grid.replaceChildren();
      for (const o of options.slice(page * perPage, (page + 1) * perPage)) {
        const b = el('button', 'look-option');
        b.type = 'button';
        b.dataset.option = o.value;
        const title = kind === 'viz' ? W.shortViz[o.value] || o.text : o.text;
        b.append(sample(kind, o.value), el('span', 'look-caption', title));
        label(b, o.text);
        b.onclick = () => {
          if (select.disabled) return;
          select.value = o.value;
          select.dispatchEvent(new Event('change', { bubbles: true }));
        };
        grid.append(b);
      }
      sync();
    }
    select.hidden = true;
    select.addEventListener('change', sync);
    if (kind === 'island') select.closest('.look-body').addEventListener('change', sync);
    field.replaceWith(group);
    group.append(header, select, grid);
    draw();
  }

  function mount(box, scroll) {
    const head = el('div', 'look-head'), nav = el('div', 'look-nav'), panels = new Map();
    head.append(el('strong', '', W.look), iconButton('i-exit', W.close, () => Look.toggle(false)));
    let page;
    for (const child of [...box.children]) {
      const h = child.matches('h3') ? child : $(':scope > h3[data-section]', child);
      if (h) {
        const id = h.dataset.section;
        page = el('section', 'look-body');
        page.id = 'look-' + id;
        page.setAttribute('aria-label', h.textContent);
        const b = el('button');
        b.type = 'button';
        b.dataset.section = id;
        b.setAttribute('aria-controls', page.id);
        b.append(icon('i-' + icons[id]), el('span', '', W.lookTabs[id] || h.textContent));
        b.title = h.textContent;
        b.onclick = () => { show(id); store('lookTab', id); };
        panels.set(id, { page, b });
        h.remove();
        if (h === child) continue;
      }
      page.append(child);
    }
    box.replaceChildren(head, nav);
    for (const id of Object.keys(icons)) {
      const p = panels.get(id);
      if (p) { nav.append(p.b); box.append(p.page); }
    }
    function show(active) {
      for (const [id, p] of panels) {
        const on = active === id;
        p.b.setAttribute('aria-pressed', on);
        p.page.hidden = !on;
        if (!on || p.ready) continue;
        p.ready = true;
        for (const r of $$('.field input[type=range]', p.page)) range(r.closest('.field'));
        for (const s of $$('select[data-gallery]', p.page)) gallery(s);
      }
    }
    const saved = stored('lookTab', 'backdrop'), active = panels.has(saved) ? saved : 'backdrop';
    show(active);
    if (scroll) panels.get(active).page.scrollTop = scroll;
  }
  return { heading, mount, range, fit, sliders };
})();
