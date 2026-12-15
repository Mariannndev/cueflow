'use strict';
// A saved preference is distinct from the effect currently allowed over the background.
Object.assign(Words.uk, {
  glowKinds: { soft: 'М’яке', halo: 'Ореол', rays: 'Промені', wings: 'Крила', line: 'Обрій', crown: 'Корона' },
  glowSize: 'Розмір', glowBass: 'Реакція на бас', glowHide: 'Ховати під час кліпу', glowReset: 'Скинути',
  glowAuto: 'З обкладинки', glowPaused: 'Сяйво повернеться після кліпу', glowHeading: 'Стиль сяйва',
});
Object.assign(Words.en, {
  glowKinds: { soft: 'Soft', halo: 'Halo', rays: 'Rays', wings: 'Wings', line: 'Horizon', crown: 'Crown' },
  glowSize: 'Size', glowBass: 'Bass response', glowHide: 'Hide during videos', glowReset: 'Reset',
  glowAuto: 'From cover', glowPaused: 'Glow will return after the video', glowHeading: 'Glow style',
});

const Glow = (() => {
  const defaults = { kind: 'soft', spread: 100, beat: 100, tint: 'cover', hideVideo: true };
  function normalize(v) {
    if (!Object.hasOwn(Words.uk.glowKinds, v.kind)) v.kind = defaults.kind;
    if (!/^#[\da-f]{6}$/i.test(v.tint)) v.tint = 'cover';
    if (typeof v.hideVideo !== 'boolean') v.hideVideo = true;
    for (const [key, lo, hi] of [['spread', 60, 180], ['beat', 0, 160], ['strength', 10, 180]])
      v[key] = Number.isFinite(v[key]) ? clamp(v[key], lo, hi) : 100;
  }

  // Bake each light into a transparent texture. A beat changes the scale and alpha of one
  // drawImage call, without constructing gradients or applying full-screen canvas blur.
  function light(cv, kind, tint) {
    const ctx = cv.getContext('2d');
    ctx.save();
    ctx.clearRect(0, 0, cv.width, cv.height);
    ctx.translate(cv.width / 2, cv.height / 2);
    ctx.scale(cv.width / 2, cv.height / 2);
    function spot(x, y, w, h, alpha, angle = 0, ring = false) {
      ctx.save(); ctx.translate(x, y); ctx.rotate(angle); ctx.scale(w, h);
      const radial = ctx.createRadialGradient(0, 0, 0, 0, 0, 1);
      radial.addColorStop(0, ring ? 'transparent' : '#fff');
      if (ring) {
        radial.addColorStop(.49, 'rgba(255,255,255,.08)');
        radial.addColorStop(.66, 'white');
        radial.addColorStop(.72, 'rgba(255,255,255,.55)');
      } else {
        radial.addColorStop(.37, 'rgba(255,255,255,.79)');
        radial.addColorStop(.73, 'rgba(255,255,255,.18)');
      }
      radial.addColorStop(1, 'transparent');
      ctx.globalAlpha = alpha;
      ctx.fillStyle = radial; ctx.fillRect(-1, -1, 2, 2); ctx.restore();
    }
    if (kind === 'soft') spot(0, 0, 1, 1, 1);
    if (kind === 'halo') {
      spot(0, 0, .94, .94, 1, 0, true);
      spot(0, 0, .79, .79, .37);
    }
    if (kind === 'rays') {
      spot(0, 0, .76, .76, .75);
      for (let i = 0; i < 18; i++) spot(0, 0, 1 - .24 * (i % 3) / 2, .041, .83, i * Math.PI / 18);
    }
    if (kind === 'wings') {
      for (const side of [-1, 1]) {
        spot(.46 * side, -.23, .61, .22, 1, -.7 * side);
        spot(.48 * side, .19, .52, .18, .88, .49 * side);
        spot(.48 * side, -.01, .5, .35, .47);
      }
    }
    if (kind === 'line') {
      spot(0, 0, 1, .30, .92);
      spot(0, 0, 1, .057, 1);
      spot(0, 0, .68, .61, .57);
    }
    if (kind === 'crown') {
      spot(0, -.27, .83, .56, .7);
      for (let i = -3; i <= 3; i++) {
        const angle = i * .41;
        spot(.46 * Math.sin(angle), -.46 * Math.cos(angle), i % 2 ? .38 : .54, .112, 1, angle - Math.PI / 2);
      }
    }
    ctx.globalCompositeOperation = 'source-in';
    ctx.fillStyle = tint;
    ctx.fillRect(-1, -1, 2, 2);
    ctx.restore();
  }

  const texture = el('canvas');
  let previous = '';
  function release() {
    if (!previous) return;
    texture.width = texture.height = 0;
    previous = '';
  }
  function draw(g, v, c, accent, lows, pulse) {
    const tint = v.tint === 'cover' ? accent : v.tint;
    const key = v.kind + tint;
    if (key !== previous) {
      if (!texture.width) texture.width = texture.height = 512;
      light(texture, v.kind, tint);
      previous = key;
    }
    const energy = reduced.matches ? 0 : clamp((lows * .78 + pulse * .36) * v.beat / 100, 0, 1);
    const r = c.r * (1.32 + v.spread * .012 + energy * .95);
    g.save();
    g.globalAlpha = Math.min(1, (.50 + energy * .5) * v.strength / 100);
    g.drawImage(texture, c.x - r, c.y - r, 2 * r, 2 * r);
    g.restore();
  }

  function panel(v, update) {
    const box = el('section', 'glow-options');
    const title = el('div', 'glow-title');
    const reset = el('button', 'glow-reset', W.glowReset);
    reset.type = 'button';
    title.append(el('span', '', W.glowHeading), reset);
    const gallery = el('div', 'glow-gallery');
    gallery.setAttribute('role', 'group');
    label(gallery, W.glowHeading);
    const colors = el('div', 'glow-colors');
    const auto = el('button', 'glow-auto', W.glowAuto);
    auto.type = 'button';
    const own = el('input', 'dot');
    own.type = 'color';
    label(own, W.colorOwn);
    colors.append(auto, own);
    const hide = el('input', 'switch');
    hide.type = 'checkbox';
    const check = el('label', 'glow-check');
    check.append(el('span', '', W.glowHide), hide);
    const sliders = [];
    function slider(key, name, min, max) {
      const line = el('label', 'glow-range'), input = el('input'), value = el('span');
      Object.assign(input, { type: 'range', min, max, step: 5 });
      input.dataset.glow = key;
      label(input, name);
      const sync = () => { input.value = v[key]; value.textContent = v[key] + '%'; paint(input); };
      input.oninput = () => { update({ [key]: +input.value }); sync(); };
      sliders.push(sync);
      line.append(el('span', '', name), input, value);
      return line;
    }
    function refresh() {
      const fromCover = v.tint === 'cover';
      const tint = fromCover ? getComputedStyle(document.documentElement).getPropertyValue('--accent').trim() || '#cfd2dc' : v.tint;
      auto.setAttribute('aria-pressed', fromCover);
      own.classList.toggle('used', !fromCover);
      if (!fromCover) own.value = v.tint;
      hide.checked = v.hideVideo;
      for (const b of gallery.children) {
        b.setAttribute('aria-pressed', b.dataset.kind === v.kind);
        light(b.firstChild, b.dataset.kind, tint);
      }
      sliders.forEach(sync => sync());
    }
    for (const [id, name] of Object.entries(W.glowKinds)) {
      const b = el('button'), sample = el('canvas');
      sample.width = sample.height = 96;
      b.type = 'button'; b.dataset.kind = id;
      b.append(sample, el('span', '', name));
      b.onclick = () => { update({ kind: id }); refresh(); };
      gallery.append(b);
    }
    own.value = v.tint === 'cover' ? '#ad93ff' : v.tint;
    own.oninput = () => { update({ tint: own.value }); refresh(); };
    auto.onclick = () => { update({ tint: 'cover' }); refresh(); };
    hide.onchange = () => update({ hideVideo: hide.checked });
    reset.onclick = () => { update({ ...defaults, strength: 100 }); refresh(); };
    box.append(title, gallery, colors, slider('strength', W.vizStrength, 10, 180), slider('spread', W.glowSize, 60, 180),
      slider('beat', W.glowBass, 0, 160), check, el('div','glow-paused',W.glowPaused));
    refresh();
    return box;
  }
  return { defaults, normalize, draw, release, panel };
})();
