'use strict';
// A tooltip in the stage's own look for the icon buttons: it comes sooner than the system one, also on keyboard focus.
(() => {
  const box = document.createElement('div');
  box.id = 'tip';
  box.setAttribute('aria-hidden', 'true'); // the buttons carry the same words as their aria-label
  document.body.append(box);
  let owner = null, text = '', timer = 0, last = 0;

  function show() {
    if (!owner?.isConnected) return hide();
    // while ours is up the system tooltip has to stay away
    if (owner.title) { text = owner.title; owner.title = ''; }
    box.textContent = text;
    const r = owner.getBoundingClientRect(), w = box.offsetWidth, h = box.offsetHeight;
    box.style.left = Math.max(8, Math.min(innerWidth - w - 8, r.left + r.width / 2 - w / 2)) + 'px';
    box.style.top = (r.top - h - 8 < 8 ? r.bottom + 8 : r.top - h - 8) + 'px';
    box.classList.add('on');
  }
  function hide() {
    clearTimeout(timer);
    if (box.classList.contains('on')) last = performance.now();
    box.classList.remove('on');
    if (owner && !owner.title && text) owner.title = text;
    owner = null; text = '';
  }
  function enter(e) {
    const b = e.target.closest?.('button.icon');
    if (b === owner) return;
    hide();
    if (!b?.title) return;
    owner = b; text = b.title;
    timer = setTimeout(show, performance.now() - last < 300 ? 0 : 400); // moving along a row: no new wait
  }
  document.addEventListener('pointerover', (e) => { if (e.pointerType !== 'touch') enter(e); });
  document.addEventListener('focusin', (e) => { if (e.target.matches?.(':focus-visible')) enter(e); });
  document.addEventListener('focusout', hide);
  document.addEventListener('pointerdown', hide, true);
  document.addEventListener('keydown', (e) => { if (e.key === 'Escape') hide(); });
  document.documentElement.addEventListener('pointerleave', hide);
})();
