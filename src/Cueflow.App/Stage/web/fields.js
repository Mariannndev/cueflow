'use strict';
// A full-stage music visualizer (Aurora) drawn on #viz behind the covers.
// Each scene fades in while music plays, fades out smoothly on pause/silence, and settles to 0 fps at rest.

Object.assign(Words.uk, {
  fieldTitle: { ribbons: 'Північне сяйво' },
  fieldSets: {
    ribbons: { power: 'Яскравість', wave: 'Хвиля', height: 'Висота', blur: 'Розмиття', hue: 'Зсув кольору', sky: 'Темне небо', stars: 'Зорі', speed: 'Швидкість' },
  },
  fieldGroups: { ribbons: { power: 'Сяйво', blur: 'Вигляд', sky: 'Небо' } },
});
Object.assign(Words.en, {
  fieldTitle: { ribbons: 'Aurora' },
  fieldSets: {
    ribbons: { power: 'Intensity', wave: 'Wave', height: 'Height', blur: 'Blur', hue: 'Hue shift', sky: 'Dark sky', stars: 'Stars', speed: 'Speed' },
  },
  fieldGroups: { ribbons: { power: 'Aurora', blur: 'Look', sky: 'Sky' } },
});

const Fields = (() => {
  const TAU = Math.PI * 2;
  const STILL_TIME = 4.2;
  // Settings schema for LookCards.fit / LookCards.sliders: [min, max, step, start, unit].
  const DEFS = {
    ribbons: {
      power: [20, 150, 5, 100, '%'],
      wave: [0, 260, 10, 120, '%'],
      height: [40, 150, 5, 100, '%'],
      blur: [8, 110, 2, 40, 'px'],
      hue: [-180, 180, 5, 0, '°'],
      sky: [0, 100, 5, 60, '%'],
      stars: true,
      speed: [20, 260, 10, 100, '%'],
    },
  };

  const has = (name) => Object.hasOwn(DEFS, name);

  function normalize(v) {
    const saved = v.fields && typeof v.fields === 'object' ? v.fields : {};
    v.fields = {
      ribbons: LookCards.fit(DEFS.ribbons, saved.ribbons),
    };
  }

  function panel(name, values, change) {
    return LookCards.sliders(W.fieldTitle[name], DEFS[name], W.fieldSets[name], values, change, W.fieldGroups[name]);
  }

  // ---------- colour helpers (cached per rgb string) ----------
  let lastRgbStr = '';
  const baseRgb = [255, 255, 255];
  const baseHsl = [220, 0.2, 0.8];

  function parseRgb(str) {
    if (str === lastRgbStr) return;
    lastRgbStr = str || '255,255,255';
    const parts = lastRgbStr.split(',');
    const r = clamp(+parts[0] || 255, 0, 255);
    const g = clamp(+parts[1] || 255, 0, 255);
    const b = clamp(+parts[2] || 255, 0, 255);
    baseRgb[0] = r; baseRgb[1] = g; baseRgb[2] = b;
    const rn = r / 255, gn = g / 255, bn = b / 255;
    const mx = Math.max(rn, gn, bn), mn = Math.min(rn, gn, bn), d = mx - mn;
    let h = 0, s = 0;
    const l = (mx + mn) / 2;
    if (d > 1e-4) {
      s = l > 0.5 ? d / (2 - mx - mn) : d / (mx + mn);
      h = mx === rn ? ((gn - bn) / d + (gn < bn ? 6 : 0)) : mx === gn ? (bn - rn) / d + 2 : (rn - gn) / d + 4;
      h *= 60;
    }
    baseHsl[0] = h; baseHsl[1] = s; baseHsl[2] = l;
  }

  function hsla(h, s, l, a) {
    const hh = ((h % 360) + 360) % 360;
    return `hsla(${hh.toFixed(1)},${(s * 100).toFixed(1)}%,${(l * 100).toFixed(1)}%,${a.toFixed(3)})`;
  }

  // ---------- shared playback, fade & smoothed audio state ----------
  let vis = 0; // 0..1 linear fade progress
  let activeScene = '';
  let simT = STILL_TIME;
  let sBass = 0, sPulse = 0;
  const sBands = new Float32Array(32), QUIET = new Float32Array(32);

  function bandAvg(a, b) {
    let sum = 0;
    for (let i = a; i <= b; i++) sum += sBands[i];
    return sum / (b - a + 1);
  }

  function sampleBand(pos) {
    const p = clamp(pos, 0, 31);
    const i0 = p | 0;
    const i1 = i0 < 31 ? i0 + 1 : 31;
    return sBands[i0] + (sBands[i1] - sBands[i0]) * (p - i0);
  }

  // ---------- Scene 1: Aurora ----------
  // Broad folds of light hang from the top of the sky, one over another. They are drawn small, blurred once and
  // enlarged, so the softness costs nothing. The colours stand around the cover's own: cold above, warm below.
  const PAD = 40; // the margin keeps the blur from darkening the window's edges
  const FOLDS = [ // back to front: hue from the cover's, lightness, where it hangs, how thick, how it waves, which bands move it
    { hue: 22,  light: .46, y: .10, thick: .34, amp: .55, f: .62, g: 1.31, s: .21,  p: .3,  b0: 14, b1: 22, a: .85 },
    { hue: 0,   light: .56, y: .30, thick: .30, amp: .85, f: .78, g: 1.67, s: -.17, p: 2.6, b0: 6,  b1: 13, a: .82 },
    { hue: -34, light: .58, y: .47, thick: .22, amp: 1.0, f: .91, g: 2.03, s: .26,  p: 4.4, b0: 2,  b1: 7,  a: .74 },
    { hue: -62, light: .60, y: .58, thick: .13, amp: 1.1, f: 1.12, g: 2.41, s: -.23, p: 1.5, b0: 0,  b1: 3,  a: .62 },
    { hue: 10,  light: .70, y: .24, thick: .10, amp: 1.2, f: .97, g: 2.2,  s: .31,  p: 5.2, b0: 20, b1: 31, a: .50 },
  ];
  let sharp = null, sharpCtx = null, melted = null, meltedCtx = null, skyW = 0, skyH = 0;

  function ensureSky(w, h) {
    const iw = 220, ih = clamp(Math.round(220 * h / Math.max(1, w)), 110, 420);
    if (!sharp) {
      sharp = el('canvas');
      melted = el('canvas');
      sharpCtx = sharp.getContext('2d');
      meltedCtx = melted.getContext('2d');
    }
    if (skyW === iw && skyH === ih && sharp.width) return;
    sharp.width = melted.width = iw + PAD * 2;
    sharp.height = melted.height = ih + PAD * 2;
    skyW = iw;
    skyH = ih;
  }
  function releaseSky() {
    if (sharp) sharp.width = sharp.height = melted.width = melted.height = 0;
    skyW = skyH = 0;
  }

  // The stars stand still: the same ones every time. Only their light trembles with the treble.
  const STARS = Array.from({ length: 90 }, (_, i) => {
    const r = (k) => { const v = Math.sin(i * 127.1 + k * 311.7) * 43758.5453; return v - Math.floor(v); };
    return { x: r(1), y: r(2) ** 1.5 * .8, size: .5 + r(3) ** 4 * 1.5, light: .3 + r(4) * .7, beat: r(5) * TAU, pace: .5 + r(6) * 1.6 };
  });

  function drawRibbons(g, cfg, ctx, alpha) {
    const { w, h, s } = ctx;
    if (w < 2 || h < 2) return;
    ensureSky(w, h);
    const iw = skyW, ih = skyH, ow = sharp.width, oh = sharp.height, sc = sharpCtx, mc = meltedCtx;
    const t = reduced.matches ? STILL_TIME : simT, beat = reduced.matches ? .2 : sBass;
    const hue = baseHsl[0] + cfg.hue, sat = clamp(baseHsl[1] * .75 + .3, .12, .92) * (baseHsl[1] < .06 ? .3 : 1);
    // Around blue and green the neighbours look like one light; around red and yellow they would make a rainbow.
    const spread = .55 + .45 * clamp(1 - Math.abs(((hue - 185) % 360 + 540) % 360 - 180) / 130, 0, 1) ** .5;
    const zone = ih * .52 * cfg.height / 100, wave = ih * .085 * cfg.wave / 100;

    // The night itself: deep, in the same hue. Without it light on a bright cover is only a stain.
    if (cfg.sky) {
      const night = g.createLinearGradient(0, 0, 0, h), deep = cfg.sky / 100 * alpha;
      night.addColorStop(0, hsla(hue + 8, Math.min(.7, sat), .10, .96 * deep));
      night.addColorStop(.55, hsla(hue, Math.min(.7, sat), .075, .9 * deep));
      night.addColorStop(1, hsla(hue - 8, Math.min(.6, sat), .05, .62 * deep));
      g.fillStyle = night;
      g.fillRect(0, 0, w, h);
    }
    if (cfg.stars) {
      const shine = reduced.matches ? 0 : bandAvg(18, 31);
      for (const star of STARS) {
        const glint = .62 + .38 * Math.sin(t * star.pace * 2 + star.beat);
        g.globalAlpha = clamp(star.light * glint * (.62 + shine * .9) * alpha, 0, 1);
        g.fillStyle = '#eef6ff';
        g.beginPath();
        g.arc(star.x * w, star.y * h, star.size * (1 + shine * .35 * glint), 0, TAU);
        g.fill();
      }
      g.globalAlpha = 1;
    }

    sc.globalCompositeOperation = 'source-over';
    sc.clearRect(0, 0, ow, oh);
    const STEPS = 34, from = -PAD / iw, reach = 1 + 2 * PAD / iw;
    for (const f of FOLDS) {
      const energy = reduced.matches ? .3 : bandAvg(f.b0, f.b1);
      const amp = wave * f.amp * (.75 + energy * .7 + beat * .25), half = zone * f.thick * (.82 + beat * .3 + energy * .25) / 2;
      const mid = PAD + f.y * zone + beat * zone * .03;
      const line = (u) => mid + amp * (Math.sin(u * f.f * TAU + t * f.s + f.p) + .45 * Math.sin(u * f.g * TAU - t * f.s * 1.4 + f.p * 2.1));
      const fold = (u) => .62 + .38 * Math.sin(u * (f.f + .5) * TAU + t * f.s * .8 + f.p * 1.7); // where the cloth turns edge-on it thins
      sc.beginPath();
      for (let i = 0; i <= STEPS; i++) { const u = from + reach * i / STEPS; sc.lineTo(PAD + u * iw, line(u) - half * fold(u) * 1.25); }
      for (let i = STEPS; i >= 0; i--) { const u = from + reach * i / STEPS; sc.lineTo(PAD + u * iw, line(u) + half * fold(u)); }
      sc.closePath();
      // Along the sky the colour drifts, and it is never the same on both sides.
      const drift = 16 * Math.sin(t * .13 + f.p), colours = sc.createLinearGradient(PAD, 0, PAD + iw, 0);
      const light = clamp(f.light + beat * .10 + energy * .05, .3, .84), a = clamp(f.a * (.72 + energy * .4 + beat * .2), 0, .96);
      colours.addColorStop(0, hsla(hue + (f.hue + 14 + drift) * spread, sat, light * .92, a * .9));
      colours.addColorStop(.35, hsla(hue + f.hue * spread, sat, light, a));
      colours.addColorStop(.68, hsla(hue + (f.hue - 18 + drift) * spread, sat, Math.min(.86, light * 1.12), a));
      colours.addColorStop(1, hsla(hue + (f.hue + 6) * spread, sat, light * .88, a * .86));
      sc.fillStyle = colours;
      sc.fill();
    }

    const soft = clamp(cfg.blur * iw / 1440 * 1.15, 1, 24);
    mc.globalCompositeOperation = 'source-over';
    mc.clearRect(0, 0, ow, oh);
    mc.filter = `blur(${soft.toFixed(1)}px)`;
    mc.drawImage(sharp, 0, 0);
    mc.filter = 'none';
    // The light comes from above: at the very top it is a little dimmer, below the last fold it is gone.
    const mask = mc.createLinearGradient(0, PAD, 0, PAD + Math.min(ih, zone * 1.25 + wave));
    mask.addColorStop(0, 'rgba(0,0,0,.72)');
    mask.addColorStop(.2, 'rgba(0,0,0,1)');
    mask.addColorStop(.6, 'rgba(0,0,0,.92)');
    mask.addColorStop(1, 'rgba(0,0,0,0)');
    mc.globalCompositeOperation = 'destination-in';
    mc.fillStyle = mask;
    mc.fillRect(0, 0, ow, oh);

    g.save();
    g.globalAlpha = clamp(alpha * cfg.power / 100 * clamp(s, .3, 1.4) * .88, 0, 1);
    g.imageSmoothingEnabled = true;
    g.imageSmoothingQuality = soft < 3 ? 'high' : 'medium'; // a soft picture hides the cheaper way to enlarge it
    g.drawImage(melted, PAD, PAD, iw, ih, 0, 0, w, h);
    g.restore();
  }

  // ---------- lifecycle & main draw entry ----------
  function select(name) {
    if (name === activeScene) return;
    if (activeScene === 'ribbons' && name !== 'ribbons') releaseSky();
    activeScene = name || '';
  }

  function release() {
    select('');
    releaseSky();
    vis = 0;
    sBass = 0;
    sPulse = 0;
    sBands.fill(0);
  }

  function stepAudio(dt, ctx) {
    const { now, bass, pulse, quiet, playing } = ctx;
    const live = !quiet && playing;
    const targetBass = live ? clamp(bass, 0, 1) : 0;
    const targetPulse = live ? clamp(pulse, 0, 1) : 0;
    sBass += (targetBass - sBass) * (1 - Math.exp(-dt * (targetBass > sBass ? 8 : 3.5)));
    sPulse += (targetPulse - sPulse) * (1 - Math.exp(-dt * (targetPulse > sPulse ? 12 : 3.5)));
    const atk = 1 - Math.exp(-dt * 10), rel = 1 - Math.exp(-dt * 4);
    for (let i = 0; i < 32; i++) {
      const target = live ? clamp(now[i] || 0, 0, 1) : 0;
      sBands[i] += (target - sBands[i]) * (target > sBands[i] ? atk : rel);
    }
  }

  function draw(g, name, cfg, ctx) {
    select(name);
    parseRgb(ctx.rgb);
    const dt = ctx.dt || 0;
    const isReduced = reduced.matches;

    if (isReduced) {
      vis = ctx.playing ? 1 : 0;
    } else {
      const wantOn = ctx.playing && !ctx.quiet;
      if (wantOn) vis = Math.min(1, vis + dt / 0.6);
      else vis = Math.max(0, vis - dt / 1.0);
      if (vis < 0.0005) vis = 0;

      stepAudio(dt, ctx);
      const speedMul = (cfg.speed || 100) / 100;
      simT += dt * speedMul;
    }

    if (vis <= 0) return false;
    const alpha = vis * vis * (3 - 2 * vis); // smoothstep fade curve
    if (name === 'ribbons') drawRibbons(g, cfg, ctx, alpha);

    // Keep the loop alive while fading in/out or actively playing (never loop in reduced motion).
    return !isReduced && vis > 0;
  }

  return { has, normalize, panel, draw, release };
})();
