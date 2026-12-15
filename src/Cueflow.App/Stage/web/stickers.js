'use strict';
// Stickers over the covers: pictures the owner adds (the subject cut out of a photo, or the photo as it is).
// A click picks one: a frame with handles turns it (the round one on top) and resizes it (the corner), and a small
// panel beside it sets an outline, a shadow, mirroring, see-through and round corners. Drag moves it; the wheel
// resizes and Shift (or Ctrl) + wheel turns it too. Places are parts of the window, so they stay put when it changes size.

Object.assign(Words.uk, {
  stickers: 'Стікери', stickerCut: 'Вирізати з фото', stickerPhoto: 'Фото як є', stickerStraight: 'Вирівняти', stickerRemove: 'Прибрати', stickerHide: 'Показувати стікери',
  stickerEdit: 'Стікер', stickerOutline: 'Обведення', stickerWidth: 'Товщина', stickerShadow: 'Тінь', stickerFlip: 'Віддзеркалити', stickerOpacity: 'Прозорість',
  stickerRound: 'Заокруглення', stickerNone: 'Без обведення', stickerWhite: 'Біле', stickerBlack: 'Чорне', stickerCover: 'Як обкладинка', stickerOwn: 'Свій колір',
  stickerTurn: 'Тягніть, щоб повернути', stickerSize: 'Тягніть, щоб змінити розмір',
});
Object.assign(Words.en, {
  stickers: 'Stickers', stickerCut: 'Cut out of a photo', stickerPhoto: 'Photo as it is', stickerStraight: 'Straighten', stickerRemove: 'Remove', stickerHide: 'Show stickers',
  stickerEdit: 'Sticker', stickerOutline: 'Outline', stickerWidth: 'Width', stickerShadow: 'Shadow', stickerFlip: 'Mirror', stickerOpacity: 'Opacity',
  stickerRound: 'Round corners', stickerNone: 'No outline', stickerWhite: 'White', stickerBlack: 'Black', stickerCover: 'Like the cover', stickerOwn: 'Own colour',
  stickerTurn: 'Drag to turn', stickerSize: 'Drag to resize',
});

const Stickers = (() => {
  const layer = el('div');
  layer.id = 'stickers';
  $('#carousel').after(layer); // over the covers, under the panels, the player and the dialogs
  const panel = el('div', 'stickeredit');
  panel.hidden = true;
  panel.setAttribute('role', 'dialog');
  document.body.append(panel);
  let items = [], saving = {}, shown = stored('stickersOn', true), picked = null;
  // Outlines: one SVG filter per sticker that widens the picture's own shape and paints it (clean on any cut-out).
  const ns = 'http://www.w3.org/2000/svg', defs = document.createElementNS(ns, 'svg');
  defs.setAttribute('width', '0'); defs.setAttribute('height', '0'); defs.setAttribute('aria-hidden', 'true');
  defs.style.position = 'absolute';
  document.body.append(defs);
  function outline(i, color, width) {
    const id = 'stk-line-' + i;
    let f = defs.querySelector('#' + id);
    if (!f) {
      f = document.createElementNS(ns, 'filter');
      f.id = id;
      for (const [k, v] of [['x', '-25%'], ['y', '-25%'], ['width', '150%'], ['height', '150%'], ['color-interpolation-filters', 'sRGB']]) f.setAttribute(k, v);
      f.innerHTML = '<feMorphology in="SourceAlpha" operator="dilate" result="wide"/><feFlood/><feComposite in2="wide" operator="in" result="ring"/>'
        + '<feMerge><feMergeNode in="ring"/><feMergeNode in="SourceGraphic"/></feMerge>';
      defs.append(f);
    }
    f.querySelector('feMorphology').setAttribute('radius', width);
    f.querySelector('feFlood').setAttribute('flood-color', color === 'accent' ? getComputedStyle(document.documentElement).getPropertyValue('--accent').trim() || '#fff' : color);
    return `url(#${id})`;
  }
  layer.hidden = !shown;

  // ---------- drawing one ----------
  function look(box, s) {
    box.style.left = (s.x * 100) + '%';
    box.style.top = (s.y * 100) + '%';
    box.style.width = s.size + 'px';
    box.style.transform = `translate(-50%, -50%) rotate(${s.angle}deg)`;
    const img = box.firstChild;
    const ring = s.outline ? outline(s.i, s.outline, s.outlineWidth || 4) : '';
    img.style.filter = [ring, s.shadow !== false ? 'drop-shadow(0 6px 14px rgba(0,0,0,.45))' : ''].filter(Boolean).join(' ') || 'none';
    img.style.transform = s.flip ? 'scaleX(-1)' : '';
    img.style.opacity = s.opacity ?? 1;
    img.style.borderRadius = (s.round || 0) + '%';
  }
  const moved = (s) => ({ cmd: 'stickerMove', i: s.i, x: s.x, y: s.y, size: s.size, angle: s.angle,
    outline: s.outline || '', outlineWidth: s.outlineWidth || 4, shadow: s.shadow !== false, flip: !!s.flip, opacity: s.opacity ?? 1, round: s.round || 0 });
  function save(s) {
    clearTimeout(saving[s.i]?.t);
    saving[s.i] = { s, t: setTimeout(() => { delete saving[s.i]; post(moved(s)); }, 350) };
  }
  // A sticker goes by its place in the list, and a removal moves the ones after it up: changes still waiting are sent
  // first (they name the places as they are now), and the removed sticker's own change is dropped.
  function remove(s) {
    for (const [i, wait] of Object.entries(saving)) {
      clearTimeout(wait.t);
      if (+i !== s.i) post(moved(wait.s));
    }
    saving = {};
    post({ cmd: 'stickerRemove', i: s.i });
  }
  const centre = (box) => { const r = box.getBoundingClientRect(); return [r.left + r.width / 2, r.top + r.height / 2]; };

  function render() {
    layer.replaceChildren(...items.map((s) => {
      const box = el('div', 'sticker'), img = el('img');
      img.src = s.url;
      img.alt = '';
      img.draggable = false;
      const turn = el('span', 'turn'), grow = el('span', 'grow');
      label(turn, W.stickerTurn);
      label(grow, W.stickerSize);
      box.append(img, el('i', 'frame'), turn, grow);
      box.s = s;
      look(box, s);
      // Moving: anywhere on the picture.
      box.onpointerdown = (e) => {
        if (e.button !== 0) return;
        e.preventDefault();
        pick(box);
        const x0 = e.clientX, y0 = e.clientY, sx = s.x, sy = s.y, part = e.target;
        box.setPointerCapture(e.pointerId);
        box.classList.add('held');
        const [cx, cy] = centre(box), a0 = Math.atan2(y0 - cy, x0 - cx) * 180 / Math.PI, angle0 = s.angle;
        const d0 = Math.hypot(x0 - cx, y0 - cy) || 1, size0 = s.size;
        box.onpointermove = (m) => {
          if (part === turn) s.angle = Math.round(angle0 + Math.atan2(m.clientY - cy, m.clientX - cx) * 180 / Math.PI - a0);
          else if (part === grow) s.size = clamp(Math.round(size0 * Math.hypot(m.clientX - cx, m.clientY - cy) / d0), 40, 600);
          else {
            s.x = clamp(sx + (m.clientX - x0) / innerWidth, 0, 1);
            s.y = clamp(sy + (m.clientY - y0) / innerHeight, 0, 1);
          }
          if (m.shiftKey && part === turn) s.angle = Math.round(s.angle / 15) * 15; // Shift: steps of 15°
          look(box, s);
          placePanel();
        };
        box.onpointerup = box.onpointercancel = () => { box.onpointermove = null; box.classList.remove('held'); save(s); };
      };
      box.onwheel = (e) => {
        e.preventDefault();
        const step = Math.sign(e.deltaY || e.deltaX);
        if (e.shiftKey || e.ctrlKey) s.angle = Math.round(s.angle - step * 5) % 360;
        else s.size = clamp(Math.round(s.size * (step > 0 ? .92 : 1.08)), 40, 600);
        look(box, s);
        placePanel();
        save(s);
      };
      box.oncontextmenu = (e) => { e.preventDefault(); pick(box); };
      if (picked && picked.s.i === s.i) { picked = box; box.classList.add('picked'); }
      return box;
    }));
    if (picked && !picked.isConnected) pick(null);
  }

  // ---------- the panel for the picked one ----------
  function pick(box) {
    if (picked === box) return;
    picked?.classList.remove('picked');
    picked = box;
    box?.classList.add('picked');
    panel.hidden = !box;
    if (box) { fill(); placePanel(); }
  }
  function placePanel() {
    if (!picked || panel.hidden) return;
    const r = picked.getBoundingClientRect(), w = panel.offsetWidth, h = panel.offsetHeight;
    // Beside the sticker, on the side with more room, and always inside the window.
    let x = r.right + 14 + w < innerWidth - 8 ? r.right + 14 : r.left - 14 - w;
    x = clamp(x, 8, innerWidth - w - 8);
    panel.style.left = x + 'px';
    panel.style.top = clamp(r.top + r.height / 2 - h / 2, 8, innerHeight - h - 8) + 'px';
  }
  function fill() {
    const s = picked.s, redo = () => { look(picked, s); save(s); };
    const f = (text, c) => { const l = el('label', 'field'); l.append(el('span', '', text), c); return l; };
    const range = (key, min, max, step, scale = 1) => {
      const r = el('input');
      Object.assign(r, { type: 'range', min, max, step });
      r.value = (s[key] ?? (key === 'opacity' ? 1 : 0)) * scale;
      paint(r);
      r.oninput = () => { paint(r); s[key] = +r.value / scale; redo(); };
      return r;
    };
    const dots = el('span', 'colors');
    const dot = (value, css, text) => {
      const b = el('button', 'dot' + (value ? '' : ' none'));
      b.type = 'button';
      if (css) b.style.background = css;
      b.setAttribute('aria-pressed', (s.outline || '') === value);
      label(b, text);
      b.onclick = () => { s.outline = value; redo(); fill(); };
      return b;
    };
    const own = el('input', 'dot');
    own.type = 'color';
    const mine = /^#[0-9a-f]{6}$/i.test(s.outline || '');
    own.value = mine ? s.outline : '#ffd37a';
    own.classList.toggle('used', mine);
    label(own, W.stickerOwn);
    own.oninput = () => { s.outline = own.value; own.classList.add('used'); redo(); };
    dots.append(dot('', '', W.stickerNone), dot('#fff', '#fff', W.stickerWhite), dot('#000', '#000', W.stickerBlack), dot('accent', 'var(--accent)', W.stickerCover), own);
    const shadow = el('input', 'switch');
    shadow.type = 'checkbox';
    shadow.checked = s.shadow !== false;
    shadow.onchange = () => { s.shadow = shadow.checked; redo(); };
    const rows = [el('h3', '', W.stickerEdit), f(W.stickerOutline, dots)];
    if (s.outline) rows.push(f(W.stickerWidth, range('outlineWidth', 1, 16, 1)));
    rows.push(f(W.stickerShadow, shadow), f(W.stickerOpacity, range('opacity', 20, 100, 5, 100)), f(W.stickerRound, range('round', 0, 50, 2)));
    const acts = el('div', 'acts');
    acts.append(
      pill(W.stickerFlip, 'i-flip', () => { s.flip = !s.flip; redo(); }),
      pill(W.stickerStraight, 'i-rotate', () => { s.angle = 0; redo(); placePanel(); }),
      pill(W.stickerRemove, 'i-trash', () => { const box = picked; pick(null); box.remove(); remove(s); }));
    panel.setAttribute('aria-label', W.stickerEdit);
    panel.replaceChildren(...rows, acts);
    placePanel();
  }
  addEventListener('pointerdown', (e) => { if (picked && !e.target.closest('.sticker, .stickeredit')) pick(null); }, true);
  addEventListener('keydown', (e) => {
    if (!picked) return;
    if (e.key === 'Escape') pick(null);
    if (e.key === 'Delete' && !e.target.closest('input, textarea')) { const s = picked.s, box = picked; pick(null); box.remove(); remove(s); }
  });
  addEventListener('resize', placePanel);
  document.addEventListener('stage-stickers', (e) => { items = e.detail.items || []; render(); });

  // ---------- the look panel ----------
  document.addEventListener('look-render', (e) => {
    const box = e.detail, row = el('div', 'stickeradd');
    row.append(pill(W.stickerCut, 'i-scissors', () => post({ cmd: 'stickerAdd', cut: true })),
      pill(W.stickerPhoto, 'i-image', () => post({ cmd: 'stickerAdd', cut: false })));
    const parts = [LookCards.heading('stickers', W.stickers), row];
    if (items.length) {
      const c = el('input', 'switch');
      c.type = 'checkbox';
      c.checked = shown;
      c.onchange = () => { shown = c.checked; layer.hidden = !shown; store('stickersOn', shown); if (!shown) pick(null); };
      const l = el('label', 'field');
      l.append(el('span', '', W.stickerHide), c);
      parts.push(l);
    }
    box.append(...parts);
  });
  return { get count() { return items.length; } };
})();
