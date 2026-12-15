'use strict';
// Live animated scenes drawn on #scene behind the stage, tinted by --accent and gently reactive to audioframe events.

const Backdrop = (() => {
  const SCENES = new Set(['rain', 'snow', 'neon', 'stars', 'aurora', 'bokeh']);
  const canvas = $('#scene');
  const ctx = canvas ? canvas.getContext('2d', { alpha: true }) : null;

  let mode = 'clip';
  let lastSent = null;
  let rafId = 0;
  let width = 0, height = 0, dpr = 1;
  let simTime = 12;
  let lastFrameAt = 0;
  let lastDrawAt = 0;
  let resizeTimer = 0;
  let accentTimers = [];

  // Accent palette derived from CSS --accent (updated via getComputedStyle when it changes).
  const probe = document.createElement('canvas');
  probe.width = probe.height = 1;
  const probeCtx = probe.getContext('2d', { willReadFrequently: true });
  let lastAccentStr = '';
  const pal = {
    cur: [207, 210, 220],
    tgt: [207, 210, 220],
    altCur: [148, 175, 232],
    altTgt: [148, 175, 232],
  };

  function rgbToHsl(r, g, b) {
    r /= 255; g /= 255; b /= 255;
    const mx = Math.max(r, g, b), mn = Math.min(r, g, b), d = mx - mn;
    let h = 0, s = 0;
    const l = (mx + mn) / 2;
    if (d > 1e-4) {
      s = l > 0.5 ? d / (2 - mx - mn) : d / (mx + mn);
      h = mx === r ? ((g - b) / d + (g < b ? 6 : 0)) : mx === g ? (b - r) / d + 2 : (r - g) / d + 4;
      h *= 60;
    }
    return [h, s, l];
  }
  function hslToRgb(h, s, l) {
    h = ((h % 360) + 360) % 360;
    const c = (1 - Math.abs(2 * l - 1)) * s;
    const x = c * (1 - Math.abs((h / 60) % 2 - 1));
    const m = l - c / 2;
    let r = 0, g = 0, b = 0;
    if (h < 60) { r = c; g = x; }
    else if (h < 120) { r = x; g = c; }
    else if (h < 180) { g = c; b = x; }
    else if (h < 240) { g = x; b = c; }
    else if (h < 300) { r = x; b = c; }
    else { r = c; b = x; }
    return [Math.round((r + m) * 255), Math.round((g + m) * 255), Math.round((b + m) * 255)];
  }
  function readAccent(snap = false) {
    const raw = getComputedStyle(document.documentElement).getPropertyValue('--accent').trim();
    if (!raw || raw === lastAccentStr) return false;
    lastAccentStr = raw;
    probeCtx.clearRect(0, 0, 1, 1);
    probeCtx.fillStyle = '#cfd2dc';
    probeCtx.fillStyle = raw;
    probeCtx.fillRect(0, 0, 1, 1);
    const d = probeCtx.getImageData(0, 0, 1, 1).data;
    const r = d[0], g = d[1], b = d[2];
    const [h, s, l] = rgbToHsl(r, g, b);
    // Companion hue shifted smoothly for rich two-tone scenes (aurora, neon, bokeh, nebula).
    const alt = hslToRgb(h + 46, clamp(s * 0.95 + 0.14, 0.28, 0.92), clamp(l, 0.48, 0.72));
    pal.tgt = [r, g, b];
    pal.altTgt = alt;
    if (snap || !rafId) {
      pal.cur = [...pal.tgt];
      pal.altCur = [...pal.altTgt];
    }
    return true;
  }
  function rgba(rgb, a) {
    return `rgba(${rgb[0] | 0}, ${rgb[1] | 0}, ${rgb[2] | 0}, ${a.toFixed(3)})`;
  }
  function stepPalette(dt) {
    const k = 1 - Math.exp(-dt * 4.5);
    for (let i = 0; i < 3; i++) {
      pal.cur[i] += (pal.tgt[i] - pal.cur[i]) * k;
      pal.altCur[i] += (pal.altTgt[i] - pal.altCur[i]) * k;
    }
  }

  // Gentle audio reactivity from audioframe events; settles to 0 when silent or in demo mode.
  const audioIn = { level: 0, bass: 0, mid: 0, high: 0, pulse: 0, bands: new Float32Array(32) };
  const audio = { level: 0, bass: 0, mid: 0, high: 0, pulse: 0, bands: new Float32Array(32) };
  let audioAt = -1e9;

  document.addEventListener('audioframe', (e) => {
    const d = e.detail;
    if (!d) return;
    audioAt = performance.now();
    audioIn.level = clamp(+d.level || 0, 0, 1);
    audioIn.bass = clamp(+d.bass || 0, 0, 1);
    audioIn.mid = clamp(+d.mid || 0, 0, 1);
    audioIn.high = clamp(+d.high || 0, 0, 1);
    audioIn.pulse = clamp(+d.pulse || 0, 0, 1);
    if (Array.isArray(d.bands)) {
      for (let i = 0; i < 32; i++) audioIn.bands[i] = clamp(+d.bands[i] || 0, 0, 1);
    }
  });

  function stepAudio(dt, now) {
    const live = now - audioAt < 450;
    const keys = ['level', 'bass', 'mid', 'high', 'pulse'];
    for (const key of keys) {
      const target = live ? audioIn[key] : 0;
      const speed = target > audio[key] ? 11 : 4.2;
      audio[key] += (target - audio[key]) * (1 - Math.exp(-dt * speed));
      if (audio[key] < 0.001) audio[key] = 0;
    }
    const bk = 1 - Math.exp(-dt * (live ? 10 : 4.2));
    for (let i = 0; i < 32; i++) {
      const target = live ? audioIn.bands[i] : 0;
      audio.bands[i] += (target - audio.bands[i]) * bk;
      if (audio.bands[i] < 0.001) audio.bands[i] = 0;
    }
  }

  // Deterministic PRNG per scene seed so static frames and resets always look balanced.
  function rng(seed) {
    let s = seed >>> 0;
    return () => {
      s = (s * 1664525 + 1013904223) >>> 0;
      return s / 4294967296;
    };
  }

  // ---------- scene states ----------
  let state = null;
  let stateMode = '';

  function buildScene(name) {
    stateMode = name;
    if (name === 'rain') {
      const r = rng(101);
      const streaks = Array.from({ length: 108 }, () => {
        const z = r();
        return {
          x: r(), y: r(),
          len: 0.032 + z * 0.075,
          speed: 0.42 + z * 0.78,
          w: 0.85 + z * 1.4,
          a: 0.14 + z * 0.32,
        };
      });
      const drops = Array.from({ length: 48 }, () => ({
        x: r(), y: r(),
        r: 2.1 + r() * 4.4,
        vy: r() < 0.45 ? 0.014 + r() * 0.036 : 0,
        wobble: r() * Math.PI * 2,
        a: 0.24 + r() * 0.34,
      }));
      const glows = Array.from({ length: 7 }, (_, i) => ({
        x: 0.12 + (i / 6) * 0.76 + (r() - 0.5) * 0.14,
        y: 0.18 + r() * 0.68,
        r: 0.14 + r() * 0.16,
        alt: i % 2 === 1,
        phase: r() * Math.PI * 2,
      }));
      state = { streaks, drops, glows };
    } else if (name === 'snow') {
      const r = rng(202);
      const flakes = Array.from({ length: 140 }, (_, i) => {
        const near = i >= 124;
        const z = near ? 0.8 + r() * 0.2 : 0.15 + r() * 0.65;
        return {
          x: r(), y: r(), z, near,
          size: near ? 5.5 + r() * 7.5 : 1 + z * 3.2,
          vy: 0.024 + z * 0.075,
          vx: (r() - 0.5) * 0.018,
          phase: r() * Math.PI * 2,
          freq: 0.6 + r() * 1.1,
          a: near ? 0.18 + r() * 0.18 : 0.28 + z * 0.55,
        };
      });
      state = { flakes };
    } else if (name === 'neon') {
      const r = rng(303);
      const ribbons = Array.from({ length: 7 }, (_, i) => ({
        y: 0.2 + (i / 6) * 0.62,
        amp: 0.045 + r() * 0.075,
        freq: 1.1 + r() * 1.3,
        speed: (0.22 + r() * 0.34) * (i % 2 ? -1 : 1),
        phase: r() * Math.PI * 2,
        alt: i % 2 === 1,
        band: Math.floor((i / 7) * 24) + 2,
      }));
      const beams = Array.from({ length: 5 }, (_, i) => ({
        x: 0.12 + i * 0.19,
        w: 0.06 + r() * 0.07,
        speed: 0.08 + r() * 0.08,
        phase: r() * Math.PI * 2,
        alt: i % 2 === 0,
      }));
      const sparks = Array.from({ length: 28 }, () => ({
        x: r(), y: r(),
        vy: 0.025 + r() * 0.05,
        size: 1.2 + r() * 2.2,
        phase: r() * Math.PI * 2,
        alt: r() > 0.5,
      }));
      state = { ribbons, beams, sparks };
    } else if (name === 'stars') {
      const r = rng(404);
      const stars = Array.from({ length: 205 }, (_, i) => {
        const bright = i < 15;
        return {
          x: r(), y: r(),
          r: bright ? 1.8 + r() * 1.4 : 0.5 + r() * 1.3,
          vx: 0.0022 + r() * 0.0045,
          vy: -0.0008 - r() * 0.002,
          phase: r() * Math.PI * 2,
          freq: 0.7 + r() * 2.4,
          a: bright ? 0.75 + r() * 0.25 : 0.24 + r() * 0.56,
          bright,
          tint: r() < 0.38,
        };
      });
      const nebulae = [
        { x: 0.24, y: 0.32, r: 0.36, alt: false, phase: 0.4 },
        { x: 0.76, y: 0.26, r: 0.32, alt: true, phase: 2.1 },
        { x: 0.52, y: 0.72, r: 0.38, alt: false, phase: 4.0 },
      ];
      state = { stars, nebulae, meteor: null, nextMeteor: 5 };
    } else if (name === 'aurora') {
      const r = rng(505);
      const curtains = Array.from({ length: 5 }, (_, i) => ({
        baseY: 0.34 + i * 0.075,
        height: 0.24 + (i % 3) * 0.07,
        amp: 0.045 + r() * 0.04,
        freq: 1.4 + i * 0.35,
        speed: 0.16 + i * 0.045,
        phase: r() * Math.PI * 2,
        alt: i % 2 === 1,
        alpha: 0.18 - i * 0.018,
      }));
      const dust = Array.from({ length: 48 }, () => ({
        x: r(), y: r() * 0.72,
        r: 0.6 + r() * 1.2,
        phase: r() * Math.PI * 2,
        freq: 0.8 + r() * 1.6,
      }));
      state = { curtains, dust };
    } else if (name === 'bokeh') {
      const r = rng(606);
      const orbs = Array.from({ length: 36 }, (_, i) => {
        const z = r();
        return {
          x: r(), y: r(), z,
          r: 18 + z * 78,
          vx: (r() - 0.5) * (0.012 + z * 0.015),
          vy: -(0.008 + z * 0.022),
          phase: r() * Math.PI * 2,
          kind: i % 3, // 0: soft disc, 1: lens ring, 2: bright warm core
          alt: i % 2 === 1,
          a: 0.07 + (1 - z * 0.45) * 0.14,
        };
      });
      state = { orbs };
    }
  }

  // ---------- scene renderers ----------
  function drawRain(t, dt) {
    const w = width, h = height, c1 = pal.cur, c2 = pal.altCur;
    const boost = audio.bass * 0.45 + audio.pulse * 0.35;

    // Soft dark misted-glass veil so rain reads cleanly over both bright and dark covers.
    const veil = ctx.createLinearGradient(0, 0, 0, h);
    veil.addColorStop(0, 'rgba(6, 9, 16, 0.34)');
    veil.addColorStop(1, 'rgba(5, 7, 13, 0.48)');
    ctx.fillStyle = veil;
    ctx.fillRect(0, 0, w, h);

    // Distant blurred light pools behind the pane, tinted with the song's cover colour.
    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    const minDim = Math.min(w, h);
    for (const g of state.glows) {
      const gx = (g.x + Math.sin(t * 0.18 + g.phase) * 0.02) * w;
      const gy = (g.y + Math.cos(t * 0.14 + g.phase) * 0.02) * h;
      const gr = g.r * minDim * (1 + audio.bass * 0.14);
      const col = g.alt ? c2 : c1;
      const alpha = (0.1 + Math.sin(t * 0.6 + g.phase) * 0.02) * (1 + boost * 0.55);
      const grad = ctx.createRadialGradient(gx, gy, 0, gx, gy, gr);
      grad.addColorStop(0, rgba(col, alpha));
      grad.addColorStop(0.55, rgba(col, alpha * 0.35));
      grad.addColorStop(1, rgba(col, 0));
      ctx.fillStyle = grad;
      ctx.beginPath();
      ctx.arc(gx, gy, gr, 0, Math.PI * 2);
      ctx.fill();
    }
    ctx.restore();

    // Falling rain streaks.
    const speedScale = 1 + audio.bass * 0.35 + audio.pulse * 0.25;
    const wind = -0.14;
    ctx.lineCap = 'round';
    for (const s of state.streaks) {
      if (dt > 0) {
        s.y += s.speed * speedScale * dt;
        s.x += wind * s.speed * speedScale * dt;
        if (s.y - s.len > 1.05) { s.y = -s.len; s.x = Math.random(); }
        if (s.x < -0.1) s.x += 1.2;
      }
      const x1 = s.x * w, y1 = s.y * h;
      const dy = s.len * h, dx = dy * wind;
      const grad = ctx.createLinearGradient(x1 - dx, y1 - dy, x1, y1);
      grad.addColorStop(0, rgba(c1, 0));
      grad.addColorStop(0.65, rgba(c1, s.a * (0.55 + boost * 0.35)));
      grad.addColorStop(1, `rgba(236, 244, 255, ${(s.a * (0.95 + audio.pulse * 0.35)).toFixed(3)})`);
      ctx.strokeStyle = grad;
      ctx.lineWidth = s.w;
      ctx.beginPath();
      ctx.moveTo(x1 - dx, y1 - dy);
      ctx.lineTo(x1, y1);
      ctx.stroke();
    }

    // Condensation droplets clinging to and trickling down the glass.
    for (const d of state.drops) {
      if (dt > 0 && d.vy > 0) {
        d.y += d.vy * (1 + audio.bass * 0.3) * dt;
        d.x += Math.sin(t * 1.4 + d.wobble) * 0.003 * dt;
        if (d.y > 1.04) { d.y = -0.02; d.x = Math.random(); }
      }
      const px = d.x * w, py = d.y * h;
      if (d.vy > 0) {
        const trail = ctx.createLinearGradient(px, py - d.r * 9, px, py);
        trail.addColorStop(0, 'rgba(255, 255, 255, 0)');
        trail.addColorStop(1, rgba(c1, d.a * 0.32));
        ctx.strokeStyle = trail;
        ctx.lineWidth = Math.max(0.8, d.r * 0.42);
        ctx.beginPath();
        ctx.moveTo(px, py - d.r * 9);
        ctx.lineTo(px, py);
        ctx.stroke();
      }
      const dg = ctx.createRadialGradient(px - d.r * 0.3, py - d.r * 0.3, 0, px, py, d.r);
      const hi = clamp(d.a * (1.2 + audio.high * 0.6), 0, 0.85);
      dg.addColorStop(0, `rgba(255, 255, 255, ${hi.toFixed(3)})`);
      dg.addColorStop(0.55, rgba(c1, d.a * 0.55));
      dg.addColorStop(1, 'rgba(255, 255, 255, 0)');
      ctx.fillStyle = dg;
      ctx.beginPath();
      ctx.arc(px, py, d.r, 0, Math.PI * 2);
      ctx.fill();
    }
  }

  function drawSnow(t, dt) {
    const w = width, h = height, c1 = pal.cur;
    const veil = ctx.createLinearGradient(0, 0, 0, h);
    veil.addColorStop(0, rgba(c1, 0.1));
    veil.addColorStop(0.5, 'rgba(8, 12, 22, 0.28)');
    veil.addColorStop(1, 'rgba(6, 10, 18, 0.42)');
    ctx.fillStyle = veil;
    ctx.fillRect(0, 0, w, h);

    const gust = Math.sin(t * 0.24) * 0.022 + audio.mid * 0.018;
    const fallScale = 1 + audio.bass * 0.22;
    const shimmer = 1 + audio.pulse * 0.3 + audio.high * 0.2;

    for (const f of state.flakes) {
      if (dt > 0) {
        f.y += f.vy * fallScale * dt;
        f.x += (f.vx + gust * f.z + Math.sin(t * f.freq + f.phase) * 0.012 * f.z) * dt;
        if (f.y > 1.05) { f.y = -0.04; f.x = Math.random(); }
        if (f.x < -0.05) f.x += 1.1;
        else if (f.x > 1.05) f.x -= 1.1;
      }
      const px = f.x * w, py = f.y * h;
      const a = clamp(f.a * shimmer, 0, 0.95);
      if (f.near || f.size > 2.6) {
        const rad = f.size * (f.near ? 1.5 : 1.35);
        const grad = ctx.createRadialGradient(px, py, 0, px, py, rad);
        grad.addColorStop(0, `rgba(248, 251, 255, ${a.toFixed(3)})`);
        grad.addColorStop(0.45, rgba(c1, a * 0.45));
        grad.addColorStop(1, 'rgba(255, 255, 255, 0)');
        ctx.fillStyle = grad;
        ctx.beginPath();
        ctx.arc(px, py, rad, 0, Math.PI * 2);
        ctx.fill();
      } else {
        ctx.fillStyle = `rgba(242, 247, 255, ${a.toFixed(3)})`;
        ctx.beginPath();
        ctx.arc(px, py, f.size, 0, Math.PI * 2);
        ctx.fill();
      }
    }
  }

  function drawNeon(t, dt) {
    const w = width, h = height, c1 = pal.cur, c2 = pal.altCur;
    const energy = audio.bass * 0.5 + audio.pulse * 0.5;

    // Deep stage backdrop with soft horizon glow.
    const bg = ctx.createLinearGradient(0, 0, 0, h);
    bg.addColorStop(0, 'rgba(6, 7, 14, 0.64)');
    bg.addColorStop(0.6, 'rgba(8, 8, 17, 0.54)');
    bg.addColorStop(1, 'rgba(4, 5, 11, 0.72)');
    ctx.fillStyle = bg;
    ctx.fillRect(0, 0, w, h);

    ctx.save();
    ctx.globalCompositeOperation = 'lighter';

    // Subtle drifting light shafts.
    for (const b of state.beams) {
      const cx = (b.x + Math.sin(t * b.speed + b.phase) * 0.08) * w;
      const bw = b.w * w;
      const col = b.alt ? c1 : c2;
      const alpha = (0.045 + energy * 0.045);
      const grad = ctx.createLinearGradient(cx - bw, 0, cx + bw, 0);
      grad.addColorStop(0, rgba(col, 0));
      grad.addColorStop(0.5, rgba(col, alpha));
      grad.addColorStop(1, rgba(col, 0));
      ctx.fillStyle = grad;
      ctx.beginPath();
      ctx.moveTo(cx - bw * 0.7, 0);
      ctx.lineTo(cx + bw * 0.7, 0);
      ctx.lineTo(cx + bw * 1.4, h);
      ctx.lineTo(cx - bw * 1.4, h);
      ctx.closePath();
      ctx.fill();
    }

    // Flowing luminous neon ribbons (multi-pass glow, no expensive canvas blur).
    const steps = 36;
    const flow = 1 + audio.bass * 0.35;
    for (const rb of state.ribbons) {
      const col = rb.alt ? c2 : c1;
      const bandVal = audio.bands[rb.band] || 0;
      const amp = rb.amp * h * (1 + audio.bass * 0.38 + bandVal * 0.45);
      const pts = [];
      for (let i = 0; i <= steps; i++) {
        const u = i / steps;
        const x = -20 + u * (w + 40);
        const bi = Math.min(31, Math.floor(u * 31));
        const localBand = audio.bands[bi] * h * 0.032;
        const wave = Math.sin(u * Math.PI * 2 * rb.freq + t * rb.speed * flow + rb.phase) * amp
          + Math.cos(u * Math.PI * 3.1 - t * rb.speed * 0.6 + rb.phase) * amp * 0.38
          - localBand;
        pts.push([x, rb.y * h + wave]);
      }
      const trace = () => {
        ctx.beginPath();
        ctx.moveTo(pts[0][0], pts[0][1]);
        for (let i = 1; i < pts.length - 1; i++) {
          const mx = (pts[i][0] + pts[i + 1][0]) * 0.5;
          const my = (pts[i][1] + pts[i + 1][1]) * 0.5;
          ctx.quadraticCurveTo(pts[i][0], pts[i][1], mx, my);
        }
        ctx.lineTo(pts[pts.length - 1][0], pts[pts.length - 1][1]);
      };

      ctx.lineJoin = 'round';
      ctx.lineCap = 'round';
      trace();
      ctx.strokeStyle = rgba(col, 0.08 + energy * 0.07);
      ctx.lineWidth = 22;
      ctx.stroke();

      trace();
      ctx.strokeStyle = rgba(col, 0.24 + energy * 0.16);
      ctx.lineWidth = 6.5;
      ctx.stroke();

      trace();
      ctx.strokeStyle = `rgba(255, 255, 255, ${(0.52 + energy * 0.34).toFixed(3)})`;
      ctx.lineWidth = 1.5;
      ctx.stroke();
    }

    // Rising neon sparks.
    for (const sp of state.sparks) {
      if (dt > 0) {
        sp.y -= sp.vy * (1 + energy * 0.7) * dt;
        sp.x += Math.sin(t * 0.9 + sp.phase) * 0.008 * dt;
        if (sp.y < -0.04) { sp.y = 1.04; sp.x = Math.random(); }
      }
      const px = sp.x * w, py = sp.y * h;
      const col = sp.alt ? c2 : c1;
      const tw = 0.45 + 0.55 * Math.sin(t * 2.6 + sp.phase);
      const rad = sp.size * 3.2;
      const grad = ctx.createRadialGradient(px, py, 0, px, py, rad);
      grad.addColorStop(0, `rgba(255, 255, 255, ${(0.65 * tw).toFixed(3)})`);
      grad.addColorStop(0.4, rgba(col, 0.42 * tw));
      grad.addColorStop(1, rgba(col, 0));
      ctx.fillStyle = grad;
      ctx.beginPath();
      ctx.arc(px, py, rad, 0, Math.PI * 2);
      ctx.fill();
    }
    ctx.restore();
  }

  function drawStars(t, dt) {
    const w = width, h = height, c1 = pal.cur, c2 = pal.altCur;

    // Deep twilight sky wash so stars stay crisp over bright album art.
    const sky = ctx.createLinearGradient(0, 0, 0, h);
    sky.addColorStop(0, 'rgba(4, 6, 15, 0.76)');
    sky.addColorStop(0.65, 'rgba(7, 9, 20, 0.64)');
    sky.addColorStop(1, 'rgba(10, 11, 24, 0.56)');
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, w, h);

    // Subtle accent-tinted nebula clouds.
    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    const minDim = Math.min(w, h);
    for (const n of state.nebulae) {
      const nx = (n.x + Math.sin(t * 0.05 + n.phase) * 0.03) * w;
      const ny = (n.y + Math.cos(t * 0.04 + n.phase) * 0.025) * h;
      const nr = n.r * minDim * (1 + audio.bass * 0.12);
      const col = n.alt ? c2 : c1;
      const a = 0.11 + audio.bass * 0.06 + audio.pulse * 0.04;
      const grad = ctx.createRadialGradient(nx, ny, 0, nx, ny, nr);
      grad.addColorStop(0, rgba(col, a));
      grad.addColorStop(0.55, rgba(col, a * 0.32));
      grad.addColorStop(1, rgba(col, 0));
      ctx.fillStyle = grad;
      ctx.beginPath();
      ctx.arc(nx, ny, nr, 0, Math.PI * 2);
      ctx.fill();
    }

    // Drifting, twinkling stars.
    const drift = 1 + audio.level * 0.35;
    const sparkle = audio.high * 0.35 + audio.pulse * 0.28;
    for (const s of state.stars) {
      if (dt > 0) {
        s.x += s.vx * drift * dt;
        s.y += s.vy * drift * dt;
        if (s.x > 1.02) s.x -= 1.04;
        if (s.y < -0.02) s.y += 1.04;
      }
      const px = s.x * w, py = s.y * h;
      const tw = 0.45 + 0.55 * Math.sin(t * s.freq + s.phase);
      const a = clamp(s.a * (0.42 + 0.58 * tw + sparkle * 0.4), 0.06, 1);
      const col = s.tint ? c1 : [238, 243, 255];

      if (s.bright) {
        const halo = s.r * (4.2 + sparkle * 2.2);
        const grad = ctx.createRadialGradient(px, py, 0, px, py, halo);
        grad.addColorStop(0, `rgba(255, 255, 255, ${a.toFixed(3)})`);
        grad.addColorStop(0.35, rgba(col, a * 0.42));
        grad.addColorStop(1, rgba(col, 0));
        ctx.fillStyle = grad;
        ctx.beginPath();
        ctx.arc(px, py, halo, 0, Math.PI * 2);
        ctx.fill();
        // Delicate 4-point glint on beacon stars.
        const arm = s.r * (3.2 + tw * 2.6 + sparkle * 2);
        ctx.strokeStyle = rgba(col, a * 0.45);
        ctx.lineWidth = 0.85;
        ctx.beginPath();
        ctx.moveTo(px - arm, py); ctx.lineTo(px + arm, py);
        ctx.moveTo(px, py - arm); ctx.lineTo(px, py + arm);
        ctx.stroke();
      } else {
        ctx.fillStyle = rgba(col, a);
        ctx.beginPath();
        ctx.arc(px, py, s.r, 0, Math.PI * 2);
        ctx.fill();
      }
    }

    // Occasional gentle shooting star (only when animating).
    if (dt > 0) {
      state.nextMeteor -= dt;
      if (!state.meteor && state.nextMeteor <= 0) {
        state.meteor = {
          x: 0.15 + Math.random() * 0.65,
          y: 0.06 + Math.random() * 0.28,
          vx: 0.36 + Math.random() * 0.2,
          vy: 0.14 + Math.random() * 0.1,
          life: 0,
          dur: 0.85 + Math.random() * 0.4,
        };
        state.nextMeteor = 5.5 + Math.random() * 6.5;
      }
      if (state.meteor) {
        const m = state.meteor;
        m.life += dt;
        m.x += m.vx * dt;
        m.y += m.vy * dt;
        const p = m.life / m.dur;
        if (p >= 1) {
          state.meteor = null;
        } else {
          const alpha = Math.sin(p * Math.PI) * 0.85;
          const x2 = m.x * w, y2 = m.y * h;
          const x1 = x2 - m.vx * w * 0.22, y1 = y2 - m.vy * h * 0.22;
          const mg = ctx.createLinearGradient(x1, y1, x2, y2);
          mg.addColorStop(0, rgba(c1, 0));
          mg.addColorStop(0.7, rgba(c1, alpha * 0.55));
          mg.addColorStop(1, `rgba(255, 255, 255, ${alpha.toFixed(3)})`);
          ctx.strokeStyle = mg;
          ctx.lineWidth = 1.6;
          ctx.beginPath();
          ctx.moveTo(x1, y1);
          ctx.lineTo(x2, y2);
          ctx.stroke();
        }
      }
    }
    ctx.restore();
  }

  function drawAurora(t) {
    const w = width, h = height, c1 = pal.cur, c2 = pal.altCur;
    const sky = ctx.createLinearGradient(0, 0, 0, h);
    sky.addColorStop(0, 'rgba(4, 8, 17, 0.62)');
    sky.addColorStop(0.65, 'rgba(6, 10, 20, 0.48)');
    sky.addColorStop(1, 'rgba(5, 7, 14, 0.58)');
    ctx.fillStyle = sky;
    ctx.fillRect(0, 0, w, h);

    // Subtle upper-sky starlight behind the curtains.
    for (const d of state.dust) {
      const tw = 0.4 + 0.6 * Math.sin(t * d.freq + d.phase);
      ctx.fillStyle = `rgba(235, 244, 255, ${(0.36 * tw).toFixed(3)})`;
      ctx.beginPath();
      ctx.arc(d.x * w, d.y * h, d.r, 0, Math.PI * 2);
      ctx.fill();
    }

    // Billowing aurora ribbons.
    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    const cols = 28;
    const lift = 1 + audio.bass * 0.34 + audio.pulse * 0.24;
    for (const c of state.curtains) {
      const colA = c.alt ? c2 : c1;
      const colB = c.alt ? c1 : c2;
      const bottom = [], top = [];
      let minTop = h, maxBot = 0;

      for (let i = 0; i <= cols; i++) {
        const u = i / cols;
        const x = -24 + u * (w + 48);
        const bi = Math.min(31, Math.floor(u * 31));
        const bWave = audio.bands[bi] * h * 0.045;
        const sway = Math.sin(u * Math.PI * 2 * c.freq + t * c.speed + c.phase) * c.amp * h
          + Math.sin(u * Math.PI * 3.7 - t * c.speed * 0.65 + c.phase * 1.4) * c.amp * h * 0.45;
        const fold = 0.72 + 0.28 * Math.sin(u * Math.PI * 4.5 + t * c.speed * 1.3 + c.phase);
        const by = c.baseY * h + sway;
        const ty = by - c.height * h * fold * lift - bWave;
        bottom.push([x, by]);
        top.push([x, ty]);
        if (ty < minTop) minTop = ty;
        if (by > maxBot) maxBot = by;
      }

      const grad = ctx.createLinearGradient(0, minTop, 0, maxBot);
      const a = c.alpha * 1.48 * (1 + audio.bass * 0.32 + audio.pulse * 0.28);
      grad.addColorStop(0, rgba(colB, 0));
      grad.addColorStop(0.28, rgba(colB, a * 0.58));
      grad.addColorStop(0.68, rgba(colA, a * 1.1));
      grad.addColorStop(0.88, rgba(colA, a * 0.42));
      grad.addColorStop(1, rgba(colA, 0));

      ctx.fillStyle = grad;
      ctx.beginPath();
      ctx.moveTo(bottom[0][0], bottom[0][1]);
      for (let i = 1; i < bottom.length; i++) ctx.lineTo(bottom[i][0], bottom[i][1]);
      for (let i = top.length - 1; i >= 0; i--) ctx.lineTo(top[i][0], top[i][1]);
      ctx.closePath();
      ctx.fill();
    }
    ctx.restore();
  }

  function drawBokeh(t, dt) {
    const w = width, h = height, c1 = pal.cur, c2 = pal.altCur;
    ctx.fillStyle = 'rgba(7, 7, 13, 0.38)';
    ctx.fillRect(0, 0, w, h);

    ctx.save();
    ctx.globalCompositeOperation = 'lighter';
    const drift = 1 + audio.mid * 0.45 + audio.bass * 0.25;
    const swell = 1 + audio.bass * 0.14 + audio.pulse * 0.1;

    for (const o of state.orbs) {
      if (dt > 0) {
        o.x += (o.vx + Math.sin(t * 0.3 + o.phase) * 0.005) * drift * dt;
        o.y += o.vy * drift * dt;
        const pad = (o.r + 20) / Math.max(1, Math.min(w, h));
        if (o.y < -pad) { o.y = 1 + pad; o.x = Math.random(); }
        if (o.x < -pad) o.x = 1 + pad;
        else if (o.x > 1 + pad) o.x = -pad;
      }
      const px = o.x * w, py = o.y * h;
      const breathe = 0.94 + 0.06 * Math.sin(t * 0.9 + o.phase);
      const rad = o.r * breathe * swell;
      const col = o.alt ? c2 : c1;
      const a = o.a * (1 + audio.pulse * 0.35 + audio.bass * 0.2);

      const grad = ctx.createRadialGradient(px, py, 0, px, py, rad);
      if (o.kind === 1) {
        // Out-of-focus lens ring bokeh.
        grad.addColorStop(0, rgba(col, a * 0.2));
        grad.addColorStop(0.7, rgba(col, a * 0.32));
        grad.addColorStop(0.88, rgba(col, a * 0.85));
        grad.addColorStop(1, rgba(col, 0));
      } else if (o.kind === 2) {
        // Bright warm core orb.
        grad.addColorStop(0, `rgba(255, 250, 245, ${(a * 0.85).toFixed(3)})`);
        grad.addColorStop(0.35, rgba(col, a * 0.65));
        grad.addColorStop(0.78, rgba(col, a * 0.18));
        grad.addColorStop(1, rgba(col, 0));
      } else {
        // Soft creamy disc.
        grad.addColorStop(0, rgba(col, a * 0.72));
        grad.addColorStop(0.62, rgba(col, a * 0.42));
        grad.addColorStop(1, rgba(col, 0));
      }
      ctx.fillStyle = grad;
      ctx.beginPath();
      ctx.arc(px, py, rad, 0, Math.PI * 2);
      ctx.fill();
    }
    ctx.restore();
  }

  // ---------- canvas sizing and loop control ----------
  function resize() {
    if (!canvas || !ctx) return;
    if (!SCENES.has(mode)) {
      if (canvas.width || canvas.height) canvas.width = canvas.height = 0;
      width = height = 0;
      return;
    }
    dpr = Math.min(window.devicePixelRatio || 1, 2);
    width = Math.max(1, innerWidth);
    height = Math.max(1, innerHeight);
    const w = Math.floor(width * dpr), h = Math.floor(height * dpr);
    if (canvas.width !== w || canvas.height !== h) { canvas.width = w; canvas.height = h; }
    ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
  }

  function renderOnce(dt, now) {
    if (!ctx || !SCENES.has(mode)) return;
    if (!width || !height) resize();
    if (stateMode !== mode || !state) buildScene(mode);
    stepPalette(dt || 1);
    stepAudio(dt, now);
    ctx.clearRect(0, 0, width, height);
    if (mode === 'rain') drawRain(simTime, dt);
    else if (mode === 'snow') drawSnow(simTime, dt);
    else if (mode === 'neon') drawNeon(simTime, dt);
    else if (mode === 'stars') drawStars(simTime, dt);
    else if (mode === 'aurora') drawAurora(simTime);
    else if (mode === 'bokeh') drawBokeh(simTime, dt);
  }

  function frame(now) {
    rafId = 0;
    if (!shouldAnimate()) return;
    rafId = requestAnimationFrame(frame);
    // Cap at ~60 fps even on 120/144 Hz screens.
    if (now - lastDrawAt < frameBudget(now, now - lastDrawAt)) return;
    const dt = Math.min(0.1, Math.max(0.001, (now - lastFrameAt) / 1000));
    lastFrameAt = now;
    lastDrawAt = now;
    simTime += dt;
    renderOnce(dt, now);
  }

  function stopLoop() {
    if (rafId) {
      cancelAnimationFrame(rafId);
      rafId = 0;
    }
  }

  function shouldAnimate() {
    return SCENES.has(mode) && !document.hidden && !reduced.matches;
  }

  function syncLoop() {
    if (!canvas || !ctx) return;
    const active = SCENES.has(mode);
    canvas.classList.toggle('on', active);
    if (!active) {
      stopLoop();
      resize();
      return;
    }
    if (!width || !height) resize();
    readAccent(reduced.matches);
    if (!shouldAnimate()) {
      stopLoop();
      // Reduced motion or light mode: draw one calm still frame while visible.
      if (!document.hidden && reduced.matches) renderOnce(0, performance.now());
      return;
    }
    if (!rafId) {
      lastFrameAt = performance.now();
      lastDrawAt = 0;
      rafId = requestAnimationFrame(frame);
    }
  }

  // Track --accent CSS transitions and html.lite changes without adding hooks to stage.js.
  function refreshAccent() {
    const changed = readAccent(!rafId);
    if (changed && !rafId && SCENES.has(mode) && !document.hidden && reduced.matches) {
      renderOnce(0, performance.now());
    }
  }
  function scheduleAccentReads() {
    if (!SCENES.has(mode)) return;
    for (const id of accentTimers) clearTimeout(id);
    accentTimers = [0, 140, 320, 520].map((ms) => setTimeout(refreshAccent, ms));
  }

  new MutationObserver((list) => {
    for (const m of list) {
      if (m.attributeName === 'style') scheduleAccentReads();
      if (m.attributeName === 'class') syncLoop();
    }
  }).observe(document.documentElement, { attributes: true, attributeFilter: ['style', 'class'] });

  document.addEventListener('visibilitychange', syncLoop);
  reduced.addEventListener('change', syncLoop);
  addEventListener('resize', () => {
    clearTimeout(resizeTimer);
    resizeTimer = setTimeout(() => {
      resize();
      if (SCENES.has(mode) && !rafId && !document.hidden && reduced.matches) renderOnce(0, performance.now());
    }, 80);
  });

  function apply(nextMode) {
    mode = nextMode && Object.hasOwn(Words.uk.backdrops, nextMode) ? nextMode : 'clip';
    document.documentElement.classList.toggle('no-video', mode !== 'clip');
    if (SCENES.has(mode) && stateMode !== mode) { resize(); buildScene(mode); }
    readAccent(true);
    syncLoop();
    if (lastSent !== mode) {
      lastSent = mode;
      post({ cmd: 'backdrop', mode });
      post({ cmd: 'audio', who: 'backdrop', on: SCENES.has(mode) }); // the sound, for the scenes to move with it
    }
  }

  resize();
  readAccent(true);

  return {
    apply,
    get mode() { return mode; },
    get running() { return !!rafId; },
  };
})();
