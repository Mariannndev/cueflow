'use strict';
// Stickers over the covers: pictures the owner adds (the subject cut out of a photo, or the photo as it is).
// Drag moves one, the wheel resizes it, Shift (or Ctrl) + wheel turns it, a right click offers to straighten or remove it.
// Places are parts of the window, so they stay where they were put when the window changes size.

Object.assign(Words.uk, { stickers: 'Стікери', stickerCut: 'Вирізати з фото', stickerPhoto: 'Фото як є', stickerStraight: 'Вирівняти', stickerRemove: 'Прибрати стікер', stickerHide: 'Показувати стікери' });
Object.assign(Words.en, { stickers: 'Stickers', stickerCut: 'Cut out of a photo', stickerPhoto: 'Photo as it is', stickerStraight: 'Straighten', stickerRemove: 'Remove sticker', stickerHide: 'Show stickers' });

const Stickers = (() => {
  const layer = el('div');
  layer.id = 'stickers';
  $('#carousel').after(layer); // over the covers, under the panels, the player and the dialogs
  const menu = el('div', 'stickermenu');
  menu.hidden = true;
  document.body.append(menu);
  let items = [], saving = {}, shown = stored('stickersOn', true);
  layer.hidden = !shown;

  function place(img, s) {
    img.style.left = (s.x * 100) + '%';
    img.style.top = (s.y * 100) + '%';
    img.style.width = s.size + 'px';
    img.style.transform = `translate(-50%, -50%) rotate(${s.angle}deg)`;
  }
  function save(s) {
    clearTimeout(saving[s.i]);
    saving[s.i] = setTimeout(() => post({ cmd: 'stickerMove', i: s.i, x: s.x, y: s.y, size: s.size, angle: s.angle }), 350);
  }
  function render() {
    layer.replaceChildren(...items.map((s) => {
      const img = el('img', 'sticker');
      img.src = s.url;
      img.alt = '';
      img.draggable = false;
      place(img, s);
      img.onpointerdown = (e) => {
        if (e.button !== 0) return;
        e.preventDefault();
        img.setPointerCapture(e.pointerId);
        img.classList.add('held');
        const x0 = e.clientX, y0 = e.clientY, sx = s.x, sy = s.y;
        img.onpointermove = (m) => {
          s.x = clamp(sx + (m.clientX - x0) / innerWidth, 0, 1);
          s.y = clamp(sy + (m.clientY - y0) / innerHeight, 0, 1);
          place(img, s);
        };
        img.onpointerup = img.onpointercancel = () => { img.onpointermove = null; img.classList.remove('held'); save(s); };
      };
      img.onwheel = (e) => {
        e.preventDefault();
        const step = Math.sign(e.deltaY || e.deltaX);
        if (e.shiftKey || e.ctrlKey) s.angle = Math.round(s.angle - step * 5) % 360;
        else s.size = clamp(Math.round(s.size * (step > 0 ? .92 : 1.08)), 40, 600);
        place(img, s);
        save(s);
      };
      img.oncontextmenu = (e) => {
        e.preventDefault();
        const b = (text, icon_, f) => { const x = el('button'); x.type = 'button'; x.append(icon(icon_), el('span', '', text)); x.onclick = () => { menu.hidden = true; f(); }; return x; };
        menu.replaceChildren(
          b(W.stickerStraight, 'i-repeat', () => { s.angle = 0; place(img, s); save(s); }),
          b(W.stickerRemove, 'i-trash', () => { img.remove(); post({ cmd: 'stickerRemove', i: s.i }); }));
        menu.hidden = false;
        menu.style.left = Math.min(e.clientX, innerWidth - menu.offsetWidth - 8) + 'px';
        menu.style.top = Math.min(e.clientY, innerHeight - menu.offsetHeight - 8) + 'px';
        menu.querySelector('button').focus();
      };
      return img;
    }));
  }
  addEventListener('pointerdown', (e) => { if (!menu.hidden && !menu.contains(e.target)) menu.hidden = true; }, true);
  addEventListener('keydown', (e) => { if (e.key === 'Escape') menu.hidden = true; });
  document.addEventListener('stage-stickers', (e) => { items = e.detail.items || []; render(); });

  // ---------- the look panel ----------
  document.addEventListener('look-render', (e) => {
    const box = e.detail, row = el('div', 'stickeradd');
    row.append(pill(W.stickerCut, 'i-scissors', () => post({ cmd: 'stickerAdd', cut: true })),
      pill(W.stickerPhoto, 'i-image', () => post({ cmd: 'stickerAdd', cut: false })));
    const parts = [el('h3', '', W.stickers), row];
    if (items.length) {
      const c = el('input', 'switch');
      c.type = 'checkbox';
      c.checked = shown;
      c.onchange = () => { shown = c.checked; layer.hidden = !shown; store('stickersOn', shown); };
      const l = el('label', 'field');
      l.append(el('span', '', W.stickerHide), c);
      parts.push(l);
    }
    box.append(...parts);
  });
  return { get count() { return items.length; } };
})();
