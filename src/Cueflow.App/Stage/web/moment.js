// "Send a moment": pick the part of the song, then copy its link, a picture card, or (own files) the sound.
const Moment = (() => {
  const box = $('#moment');
  let from = 0, to = 30, key = '';

  function card() {
    const c = el('canvas'), x = c.getContext('2d'), t = S.track;
    c.width = 1080; c.height = 1350;
    const paint = (art) => {
      const g = x.createLinearGradient(0, 0, 1080, 1350);
      g.addColorStop(0, `hsl(${hue(t.title)} 55% 30%)`); g.addColorStop(1, '#0d0d12');
      x.fillStyle = g; x.fillRect(0, 0, 1080, 1350);
      x.save(); x.beginPath(); x.roundRect(140, 130, 800, 800, 48); x.clip();
      if (art) {
        const side = Math.min(art.width, art.height);
        x.drawImage(art, (art.width - side) / 2, (art.height - side) / 2, side, side, 140, 130, 800, 800);
      } else { x.fillStyle = `hsl(${hue(t.artist)} 45% 42%)`; x.fillRect(140, 130, 800, 800); }
      x.restore();
      x.textAlign = 'center'; x.fillStyle = '#fff';
      x.font = '700 62px "Segoe UI", sans-serif'; x.fillText(t.title, 540, 1050, 940);
      x.font = '400 44px "Segoe UI", sans-serif'; x.fillStyle = '#d5d5de'; x.fillText(t.artist, 540, 1120, 940);
      x.font = '600 40px "Segoe UI", sans-serif'; x.fillStyle = '#fff'; x.fillText(`${fmt(from)} – ${fmt(to)}`, 540, 1230);
      return c.toDataURL('image/png');
    };
    return new Promise((done) => {
      const plain = () => done(paint(null));
      if (!t.art) return plain();
      const img = new Image();
      img.crossOrigin = 'anonymous';
      img.onload = () => { try { done(paint(img)); } catch { plain(); } }; // a cover that forbids copying
      img.onerror = plain;
      img.src = t.art;
    });
  }

  function draw() {
    const t = S.track, dur = Math.max(1, Math.floor(S.dur || 0));
    box.replaceChildren(el('h3', '', W.moment), el('p', 'note', `${t.title} · ${t.artist}`));
    const range = el('b');
    const edge = (text, get, set) => {
      const r = el('input'), line = el('label', 'field');
      Object.assign(r, { type: 'range', min: 0, max: dur, step: 1 });
      r.oninput = () => { set(Number(r.value)); sync(); };
      line.append(el('span', '', text), r);
      return [line, () => { r.value = get(); r.style.setProperty('--v', `${get() / dur * 100}%`); }];
    };
    const edges = [
      edge(W.clipFrom, () => from, (v) => { from = Math.min(v, dur - 1); to = Math.max(to, from + 1); }),
      edge(W.clipTo, () => to, (v) => { to = Math.max(v, 1); from = Math.min(from, to - 1); }),
    ];
    const sync = () => { range.textContent = `${fmt(from)} – ${fmt(to)}`; for (const [, s] of edges) s(); };
    const send = (action, extra) => post({ cmd: 'moment', action, from, to, ...extra });
    const buttons = el('div', 'chips');
    const add = (text, run) => { const b = el('button', 'pill', text); b.onclick = run; buttons.append(b); };
    add(W.clipLink, () => send('copy'));
    add(W.clipPicture, async () => send('image', { data: await card() }));
    if (S.ownFile) add(W.clipAudio, () => send('audio'));
    box.append(...edges.map((e) => e[0]), range, buttons);
    if (!S.ownFile) box.append(el('p', 'note', W.clipNote));
    sync();
  }

  return {
    get open() { return !box.hidden; },
    toggle(on = box.hidden) {
      if (on && !S.track) return;
      if (on) {
        Look.close(); Fx.close();
        const now = Math.floor(position()), dur = Math.floor(S.dur || 0);
        key = S.track.key;
        from = Math.max(0, now - 15); to = Math.min(dur || now + 15, from + 30);
        draw();
      }
      box.hidden = !on;
      $('[data-act=moment]').setAttribute('aria-expanded', on);
    },
    close() { this.toggle(false); },
    track() { if (!box.hidden && S.track?.key !== key) this.close(); },
  };
})();
