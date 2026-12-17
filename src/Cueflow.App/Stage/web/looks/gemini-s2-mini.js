'use strict';
(() => {
  const NS = 'http://www.w3.org/2000/svg';
  const svg = (tag, attrs = {}, parent) => {
    const n = document.createElementNS(NS, tag);
    for (const k in attrs) n.setAttribute(k, attrs[k]);
    if (parent) parent.append(n);
    return n;
  };
  const vertFrom = (e, r) => 1 - (e.clientY - r.top) / r.height;
  const knobFrom = (e, r) => {
    const deg = Math.atan2(e.clientX - r.left - r.width / 2, -(e.clientY - r.top - r.height / 2)) * 180 / Math.PI;
    return (clamp(deg, -135, 135) + 135) / 270;
  };
  const ringFrom = (e, r) => ((Math.atan2(e.clientX - r.left - r.width / 2, -(e.clientY - r.top - r.height / 2)) / (2 * Math.PI)) + 1) % 1;

  const COMMON = `
    .art{background:var(--art) center/cover no-repeat;flex:none}
    .num{font-variant-numeric:tabular-nums}
    @media (prefers-reduced-motion:reduce){*{transition-duration:0s!important;animation:none!important}}
  `;
  const add = (look) => Looks.add('gemini', 'mini', { ...look, css: COMMON + look.css });

  // 1. Обкладинка-вікно — the cover IS the whole window; controls lie on a soft shade of its colour, lyrics over a blurred copy
  add({
    name: 'Обкладинка-вікно', from: ['Rota', 'https://github.com/aalemoro/Rota'],
    from: ['Rota', 'https://github.com/aalemoro/Rota'],
    css: `
      .win{position:relative;width:326px;height:326px;border-radius:26px;overflow:hidden;background:#14151c;box-shadow:var(--sh-high),inset 1.5px 1.5px 0 rgba(255,255,255,.45),inset -1.5px -1.5px 0 rgba(0,0,0,.65)}
      .full-art{position:absolute;inset:0;background:var(--art) center/cover no-repeat;transition:transform .4s ease}
      .glaze{position:absolute;inset:0;pointer-events:none;z-index:2;background:var(--tx-dust),linear-gradient(132deg,rgba(255,255,255,.24) 0%,transparent 34%),linear-gradient(180deg,rgba(8,9,14,.34) 0%,transparent 24%)}
      .top-bar{position:absolute;left:12px;right:12px;top:12px;z-index:5;display:flex;align-items:center;justify-content:space-between}
      .plat{padding:4px 10px;border-radius:12px;background:rgba(12,13,19,.72);box-shadow:inset 0 1px 0 rgba(255,255,255,.24),0 2px 6px rgba(0,0,0,.35);font:650 11px/1.1 var(--f-show);color:#f5f6fa}
      .w-btns{display:flex;gap:5px}
      .w-btns .b{width:28px;height:28px;border-radius:50%;background:rgba(12,13,19,.68);color:#f3f4fa;box-shadow:inset 0 1px 0 rgba(255,255,255,.24),0 2px 6px rgba(0,0,0,.35)}
      .w-btns .b:hover{background:rgba(24,26,36,.88)}
      .w-btns .b svg{width:14px;height:14px}
      /* WPF-portable blurred-copy lyric capsule (no backdrop-filter) */
      .lyr-pill{position:absolute;left:16px;right:48px;top:138px;height:36px;border-radius:14px;overflow:hidden;z-index:4;box-shadow:0 8px 20px rgba(0,0,0,.45),inset 0 1px 0 rgba(255,255,255,.34)}
      .lyr-blur{position:absolute;left:-16px;top:-138px;width:326px;height:326px;background:var(--art) center/cover no-repeat;filter:blur(14px) brightness(.55) saturate(1.3);transform:scale(1.06);pointer-events:none}
      .lyr-in{position:relative;z-index:1;height:100%;padding:0 12px;display:flex;align-items:center;gap:7px;background:var(--tx-grain),rgba(14,15,22,.36)}
      .lyr-dot{width:6px;height:6px;border-radius:50%;background:var(--accent);flex:none}
      .lyric{font:600 12px/1.2 var(--f-show);color:#fff;text-shadow:0 1px 4px rgba(0,0,0,.5)}
      /* Vertical side volume capsule */
      .v-pill{position:absolute;right:12px;top:94px;width:26px;height:84px;border-radius:13px;background:rgba(12,13,19,.72);box-shadow:inset 0 1px 0 rgba(255,255,255,.24),0 4px 12px rgba(0,0,0,.4);z-index:5;display:flex;flex-direction:column;align-items:center;padding:6px 0;gap:5px}
      .v-pill svg.i{width:13px;height:13px;color:#e6e8f2;flex:none}
      .v-track{position:relative;flex:1;width:20px;display:flex;justify-content:center}
      .v-groove{width:5px;height:100%;border-radius:3px;background:rgba(255,255,255,.2);position:relative;overflow:hidden}
      .v-fill{position:absolute;left:0;right:0;bottom:0;height:calc(var(--v,.6)*100%);background:var(--accent);border-radius:3px}
      /* Lower soft shade of the cover's own colour */
      .shade-deck{position:absolute;left:0;right:0;bottom:0;height:150px;z-index:3;padding:24px 16px 13px;display:flex;flex-direction:column;justify-content:space-between;background:linear-gradient(180deg,transparent 0%,color-mix(in srgb,var(--accent) 42%,rgba(14,15,22,.82)) 32%,color-mix(in srgb,var(--accent) 52%,#0d0e15) 100%)}
      .shade-blur{position:absolute;left:-16px;right:-16px;bottom:-16px;height:140px;background:var(--art) bottom/cover no-repeat;filter:blur(20px) brightness(.48) saturate(1.4);z-index:-1;pointer-events:none;-webkit-mask-image:linear-gradient(180deg,transparent,#000 34%);mask-image:linear-gradient(180deg,transparent,#000 34%)}
      .meta{min-width:0}
      .title{font:750 16.5px/1.18 var(--f-show);color:#fff;text-shadow:0 1px 8px rgba(0,0,0,.45)}
      .artist{font:500 12.5px/1.2 "Segoe UI",sans-serif;color:rgba(255,255,255,.86);margin-top:2px}
      .s-row{display:flex;align-items:center;gap:8px}
      .tm{font:600 11px/1 var(--f-mono);color:rgba(255,255,255,.88)}
      .s-bar{position:relative;flex:1;height:16px;display:flex;align-items:center}
      .s-groove{width:100%;height:5px;border-radius:3px;background:rgba(0,0,0,.38);box-shadow:inset 0 1px 2px rgba(0,0,0,.55),0 1px 0 rgba(255,255,255,.16);overflow:hidden}
      .s-fill{height:100%;width:calc(var(--p,0)*100%);background:#fff}
      .s-knob{position:absolute;left:calc(var(--p,0)*100%);width:13px;height:9px;margin-left:-6.5px;border-radius:5px;background:#fff;box-shadow:0 1px 5px rgba(0,0,0,.6);transition:transform .12s}
      .s-bar:hover .s-knob{transform:scale(1.18)}
      .c-row{display:flex;align-items:center;justify-content:space-between}
      .tr-grp{display:flex;align-items:center;gap:8px}
      .c-row .b{width:32px;height:30px;border-radius:10px;background:rgba(12,13,20,.42);color:#fff;box-shadow:inset 0 1px 0 rgba(255,255,255,.24),0 2px 5px rgba(0,0,0,.3)}
      .c-row .b:hover{background:rgba(12,13,20,.62)}
      .c-row .b:active{transform:translateY(1.5px)}
      .c-row .b.play{width:48px;height:32px;border-radius:11px;background:#fff;color:#111218;box-shadow:0 4px 12px rgba(0,0,0,.4)}
      .liked .c-row .like svg{fill:#fff;stroke:#fff}
    `,
    mount(root, app) {
      const win = app.el('div', 'win'), fa = app.el('div', 'full-art');
      const tb = app.el('div', 'top-bar'), wb = app.el('div', 'w-btns');
      wb.append(app.btn('stage'), app.btn('close'));
      tb.append(app.el('span', 'plat', 'Spotify'), wb);

      const lp = app.el('div', 'lyr-pill'), lin = app.el('div', 'lyr-in');
      const ldot = app.el('i', 'lyr-dot'), lyric = app.el('div', 'lyric one');
      lin.append(ldot, lyric);
      lp.append(app.el('div', 'lyr-blur'), lin);

      const vp = app.el('div', 'v-pill');
      const vt = app.vol(app.el('div', 'v-track'), vertFrom);
      const vg = app.el('div', 'v-groove'); vg.append(app.el('div', 'v-fill'));
      vt.append(vg);
      vp.append(vt, app.icon('volume'));

      const sd = app.el('div', 'shade-deck'), meta = app.el('div', 'meta');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one');
      meta.append(title, artist);

      const sr = app.el('div', 's-row'), tPos = app.el('span', 'tm num'), tDur = app.el('span', 'tm num');
      const sb = app.drag(app.el('div', 's-bar'));
      const sg = app.el('div', 's-groove'); sg.append(app.el('div', 's-fill'));
      sb.append(sg, app.el('div', 's-knob'));
      sr.append(tPos, sb, tDur);

      const cr = app.el('div', 'c-row'), tg = app.el('div', 'tr-grp');
      tg.append(app.btn('prev'), app.btn('play'), app.btn('next'));
      cr.append(tg, app.btn('like'));
      sd.append(app.el('div', 'shade-blur'), meta, sr, cr);

      win.append(fa, app.el('div', 'glaze'), tb, lp, vp, sd);
      root.append(win);

      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          lyric.textContent = s.line;
          lp.style.visibility = s.line ? '' : 'hidden'; // no words, no box
          tPos.textContent = app.fmt(s.pos);
          tDur.textContent = app.fmt(s.dur);
          win.style.setProperty('--p', clamp(s.pos / (s.dur || 1), 0, 1).toFixed(4));
          win.style.setProperty('--v', s.volume.toFixed(4));
        },
        frame(a) {
          const on = app.s.playing && !reduced.matches;
          fa.style.transform = on ? `scale(${(1 + a.bass * 0.03).toFixed(3)})` : 'none';
          ldot.style.transform = `scale(${(0.85 + (on ? a.pulse * 0.45 : 0)).toFixed(2)})`;
        },
      };
    },
  });

  // 2. Круглий спектр — round window bristling with 72 thin spectrum rays all around; rim is seek, controls in lower arc
  add({
    name: 'Круглий спектр', from: ['RoundPlayer', 'https://github.com/Meti0X7CB/RoundPlayer'],
    from: ['RoundPlayer', 'https://github.com/Meti0X7CB/RoundPlayer'],
    css: `
      .orb{position:relative;width:340px;height:340px}
      .rays-svg{position:absolute;inset:0;width:340px;height:340px;pointer-events:none;z-index:1}
      .chassis{position:absolute;inset:38px;border-radius:50%;background:var(--tx-metal),radial-gradient(circle at 34% 26%,#2e3240,#15171f 68%,#0d0e14);box-shadow:0 16px 34px rgba(0,0,0,.55),inset 1.5px 1.5px 0 rgba(255,255,255,.32),inset -1px -1px 0 rgba(0,0,0,.8);z-index:2}
      .rim-svg{position:absolute;inset:0;width:264px;height:264px;pointer-events:none;z-index:3}
      .seek-hit{position:absolute;inset:0;border-radius:50%;z-index:4;-webkit-mask:radial-gradient(circle,transparent 104px,#000 106px);mask:radial-gradient(circle,transparent 104px,#000 106px)}
      .crown{position:absolute;left:50%;top:18px;transform:translateX(-50%);z-index:6;display:flex;align-items:center;gap:6px;padding:2px 8px;border-radius:13px;background:rgba(10,11,16,.72);box-shadow:inset 0 1px 0 rgba(255,255,255,.18)}
      .plat{font:650 11px/1 var(--f-show);color:var(--accent)}
      .crown .b{width:26px;height:26px;border-radius:50%;color:#d8dce8}
      .crown .b:hover{background:rgba(255,255,255,.14)}
      .crown .b svg{width:13px;height:13px}
      .center-art{position:absolute;left:50%;top:50px;width:96px;height:96px;margin-left:-48px;border-radius:50%;padding:3px;background:linear-gradient(145deg,rgba(255,255,255,.45),rgba(15,16,22,.9));box-shadow:0 8px 18px rgba(0,0,0,.6);z-index:5;pointer-events:none}
      .center-art .art{width:100%;height:100%;border-radius:50%}
      .mid-band{position:absolute;left:28px;right:28px;top:149px;z-index:5;text-align:center;pointer-events:none}
      .title{font:700 14px/1.18 var(--f-show);color:#f7f8fc}
      .artist{font:400 11.5px/1.2 "Segoe UI",sans-serif;color:#aeb4c6}
      .t-pair{margin-top:2px;font:600 11px/1.1 var(--f-mono);color:var(--accent)}
      /* Left cheek volume slider */
      .v-arc{position:absolute;left:22px;top:72px;width:24px;height:72px;z-index:6;display:flex;flex-direction:column;align-items:center;gap:3px}
      .v-arc svg.i{width:12px;height:12px;color:#aeb4c6}
      .v-slot{position:relative;flex:1;width:18px;display:flex;justify-content:center}
      .v-rail{width:4px;height:100%;border-radius:2px;background:#0a0b10;box-shadow:inset 0 1px 2px #000,0 1px 0 rgba(255,255,255,.15);position:relative;overflow:hidden}
      .v-fill{position:absolute;left:0;right:0;bottom:0;height:calc(var(--v,.6)*100%);background:#8fe3ff}
      /* Controls in a lower arc */
      .arc-btns{position:absolute;inset:0;pointer-events:none;z-index:6}
      .arc-btns .b{position:absolute;left:50%;top:50%;pointer-events:auto;width:30px;height:30px;margin:-15px;border-radius:50%;background:linear-gradient(180deg,#373c4d,#1e212c);color:#eff2fa;box-shadow:0 3px 7px rgba(0,0,0,.55),inset 0 1px 0 rgba(255,255,255,.26)}
      .arc-btns .b:hover{background:linear-gradient(180deg,#474d63,#272b38)}
      .arc-btns .b.like{transform:translate(-66px,65px)}
      .arc-btns .b.prev{transform:translate(-34px,86px)}
      .arc-btns .b.play{width:38px;height:38px;margin:-19px;transform:translate(4px,92px);background:var(--accent);color:#101218;box-shadow:0 4px 12px rgba(0,0,0,.6),inset 0 1px 0 rgba(255,255,255,.6)}
      .arc-btns .b.next{transform:translate(44px,82px)}
      .liked .arc-btns .like svg{fill:var(--accent);stroke:var(--accent)}
    `,
    mount(root, app) {
      const orb = app.el('div', 'orb');
      const rs = svg('svg', { class: 'rays-svg', viewBox: '0 0 340 340' });
      const rays = Array.from({ length: 72 }, (_, i) => {
        const a = (i * 5 - 90) * Math.PI / 180;
        return {
          ca: Math.cos(a), sa: Math.sin(a),
          el: svg('line', {
            x1: (170 + Math.cos(a) * 135).toFixed(1), y1: (170 + Math.sin(a) * 135).toFixed(1),
            x2: (170 + Math.cos(a) * 143).toFixed(1), y2: (170 + Math.sin(a) * 143).toFixed(1),
            stroke: i % 2 ? 'var(--accent)' : '#e6ecff', 'stroke-width': '2.2', 'stroke-linecap': 'round', opacity: '.45',
          }, rs),
        };
      });

      const ch = app.el('div', 'chassis');
      const ms = svg('svg', { class: 'rim-svg', viewBox: '0 0 264 264' });
      const R = 122, C = 2 * Math.PI * R;
      svg('circle', { cx: '132', cy: '132', r: R, fill: 'none', stroke: '#0b0c11', 'stroke-width': '7' }, ms);
      const prog = svg('circle', {
        cx: '132', cy: '132', r: R, fill: 'none', stroke: 'var(--accent)', 'stroke-width': '5',
        'stroke-linecap': 'round', 'stroke-dasharray': C.toFixed(1), 'stroke-dashoffset': C.toFixed(1),
        transform: 'rotate(-90 132 132)',
      }, ms);
      const bead = svg('circle', { cx: '132', cy: '10', r: '5.5', fill: '#fff', stroke: 'var(--accent)', 'stroke-width': '2.2' }, ms);

      const hit = app.drag(app.el('div', 'seek-hit'), { from: ringFrom });
      const crn = app.el('div', 'crown');
      crn.append(app.btn('stage'), app.el('span', 'plat', 'Spotify'), app.btn('close'));

      const ca = app.el('div', 'center-art'); ca.append(app.el('div', 'art'));
      const mb = app.el('div', 'mid-band');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one'), tp = app.el('div', 't-pair num');
      mb.append(title, artist, tp);

      const va = app.el('div', 'v-arc');
      const vs = app.vol(app.el('div', 'v-slot'), vertFrom);
      const vr = app.el('div', 'v-rail'); vr.append(app.el('div', 'v-fill'));
      vs.append(vr);
      va.append(vs, app.icon('volume'));

      const ab = app.el('div', 'arc-btns');
      ab.append(app.btn('like'), app.btn('prev'), app.btn('play'), app.btn('next'));

      ch.append(ms, hit, crn, ca, mb, va, ab);
      orb.append(rs, ch);
      root.append(orb);

      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          tp.textContent = `${app.fmt(s.pos)} · ${app.fmt(s.dur)}`;
          const p = clamp(s.pos / (s.dur || 1), 0, 1);
          prog.setAttribute('stroke-dashoffset', (C * (1 - Math.max(0.01, p))).toFixed(1));
          const ang = p * 2 * Math.PI - Math.PI / 2;
          bead.setAttribute('cx', (132 + Math.cos(ang) * R).toFixed(1));
          bead.setAttribute('cy', (132 + Math.sin(ang) * R).toFixed(1));
          orb.style.setProperty('--v', s.volume.toFixed(4));
        },
        frame(a) {
          const on = app.s.playing && !reduced.matches;
          for (let i = 0; i < 72; i++) {
            const b = on ? a.bands[(i * 13) % 32] : 0.08;
            const len = 139 + b * 29 + (on && i % 6 === 0 ? a.pulse * 4 : 0);
            const r = rays[i];
            r.el.setAttribute('x2', (170 + r.ca * len).toFixed(1));
            r.el.setAttribute('y2', (170 + r.sa * len).toFixed(1));
            r.el.setAttribute('opacity', (0.26 + b * 0.74).toFixed(2));
          }
        },
      };
    },
  });

  // 3. Слова на доріжках — half of a huge vinyl record enters from the left; lyric lines lie along its grooves like turning rays
  add({
    name: 'Слова на доріжках', from: ['Groovium', 'https://github.com/MuratBicici/Groovium'],
    from: ['Groovium', 'https://github.com/MuratBicici/Groovium'],
    css: `
      .grv{position:relative;width:394px;height:332px}
      /* Asymmetric D-arch vinyl plinth silhouette */
      .plinth{position:absolute;left:0;top:6px;width:392px;height:320px;border-radius:16px 160px 160px 16px;background:var(--tx-wood),linear-gradient(155deg,#3e271a,#20130c);box-shadow:var(--sh-high),inset 1.5px 1.5px 0 rgba(255,222,190,.3),inset -2px -2px 0 rgba(0,0,0,.75);overflow:hidden}
      .vinyl{position:absolute;left:-196px;top:-40px;width:400px;height:400px;border-radius:50%;background:repeating-radial-gradient(circle,#23242c 0 1.4px,#0e0f14 1.8px 4.2px);box-shadow:10px 0 26px rgba(0,0,0,.65),inset 0 0 0 2px rgba(255,255,255,.16)}
      .vinyl::after{content:"";position:absolute;inset:0;border-radius:50%;background:var(--tx-dust),conic-gradient(from 40deg,transparent 0 10%,rgba(255,255,255,.16) 17%,transparent 25% 58%,rgba(255,255,255,.12) 65%,transparent 74%);pointer-events:none}
      .v-lbl{position:absolute;left:124px;top:124px;width:152px;height:152px;border-radius:50%;padding:5px;background:var(--accent);box-shadow:0 0 0 4px #101116}
      .v-lbl .art{width:100%;height:100%;border-radius:50%}
      .v-lbl::after{content:"";position:absolute;left:69px;top:69px;width:14px;height:14px;border-radius:50%;background:#1a1b22;box-shadow:inset 0 1px 3px #000,0 0 0 2px rgba(255,255,255,.4)}
      /* Radial lyric spokes rotating line by line around the record center (x=4, y=160 in plinth) */
      .spokes{position:absolute;left:4px;top:160px;width:0;height:0;z-index:3;pointer-events:none}
      .spoke{position:absolute;left:0;top:-11px;width:288px;height:22px;padding-left:86px;display:flex;align-items:center;transform-origin:0 11px;transition:transform .42s cubic-bezier(.2,.85,.25,1),opacity .3s}
      .spoke span{font:500 11.5px/1.2 var(--f-show);color:rgba(232,235,245,.48);white-space:nowrap;overflow:hidden;text-overflow:ellipsis;max-width:194px}
      .spoke.active span{font:700 13px/1.2 var(--f-show);color:#fff;text-shadow:0 1px 6px rgba(0,0,0,.8)}
      .loupe{position:absolute;left:84px;top:145px;width:214px;height:30px;border-radius:8px;border:1.5px solid color-mix(in srgb,var(--accent) 72%,rgba(255,255,255,.35));background:rgba(14,15,22,.46);box-shadow:inset 0 1px 3px rgba(0,0,0,.55),0 2px 8px rgba(0,0,0,.35);z-index:2;pointer-events:none}
      /* Top-left brass masthead */
      .top-bar{position:absolute;left:12px;top:10px;right:68px;z-index:6;display:flex;align-items:center;justify-content:space-between}
      .plat{padding:3px 9px;border-radius:5px;background:var(--tx-metal),linear-gradient(180deg,#e7c88a,#b38c46);color:#1d140a;font:750 11px/1.1 var(--f-cond);box-shadow:0 2px 5px rgba(0,0,0,.45)}
      .w-btns{display:flex;gap:4px}
      .w-btns .b{width:27px;height:27px;border-radius:50%;background:rgba(15,16,22,.72);color:#efe4d6;box-shadow:inset 0 1px 0 rgba(255,255,255,.2)}
      .w-btns .b:hover{background:#2a2c38}
      .w-btns .b svg{width:13px;height:13px}
      /* Upper-right headshell plaque */
      .head-card{position:absolute;left:118px;right:42px;top:43px;z-index:5;padding:7px 12px 8px;border-radius:10px;background:var(--tx-metal),linear-gradient(170deg,rgba(36,39,49,.94),rgba(19,21,28,.96));box-shadow:inset 0 1px 0 rgba(255,255,255,.26),0 8px 18px rgba(0,0,0,.5)}
      .title{font:700 14.5px/1.18 var(--f-show);color:#f7f8fc}
      .artist{font:400 11.5px/1.2 "Segoe UI",sans-serif;color:#b8becf;margin-top:1px}
      /* Lower-right control & seek deck */
      .pod{position:absolute;left:112px;right:34px;bottom:14px;z-index:6;padding:8px 12px 9px;border-radius:12px;background:var(--tx-metal),linear-gradient(175deg,rgba(34,37,46,.95),rgba(17,19,26,.97));box-shadow:inset 0 1px 0 rgba(255,255,255,.26),0 10px 22px rgba(0,0,0,.55);display:flex;flex-direction:column;gap:6px}
      .s-row{display:flex;align-items:center;gap:7px}
      .tm{font:600 10.5px/1 var(--f-mono);color:#c2c7d8}
      .s-bar{position:relative;flex:1;height:15px;display:flex;align-items:center}
      .s-groove{width:100%;height:4.5px;border-radius:3px;background:#0a0b10;box-shadow:inset 0 1px 2px #000;overflow:hidden}
      .s-fill{height:100%;width:calc(var(--p,0)*100%);background:var(--accent)}
      .s-head{position:absolute;left:calc(var(--p,0)*100%);width:11px;height:11px;margin-left:-5.5px;border-radius:3px;background:#f2d496;box-shadow:0 1px 4px #000}
      .c-row{display:flex;align-items:center;gap:5px}
      .c-row .b{width:28px;height:28px;border-radius:7px;background:linear-gradient(180deg,#3a3f4f,#222530);color:#f0f2f8;box-shadow:0 2px 0 #0e1016,inset 0 1px 0 rgba(255,255,255,.22)}
      .c-row .b:hover{background:#474d61}
      .c-row .b.play{width:38px;background:var(--accent);color:#111218;box-shadow:0 2px 0 rgba(0,0,0,.6),inset 0 1px 0 rgba(255,255,255,.55)}
      .liked .c-row .like svg{fill:var(--accent);stroke:var(--accent)}
      .v-wrap{margin-left:auto;display:flex;align-items:center;gap:4px;color:#c2c7d8}
      .v-wrap svg.i{width:13px;height:13px}
      .v-bar{position:relative;width:54px;height:15px;display:flex;align-items:center}
      .v-rail{width:100%;height:4px;border-radius:2px;background:#0a0b10;overflow:hidden}
      .v-fill{height:100%;width:calc(var(--v,.6)*100%);background:#e7c88a}
    `,
    mount(root, app) {
      const grv = app.el('div', 'grv'), pl = app.el('div', 'plinth');
      const vin = app.el('div', 'vinyl'), lbl = app.el('div', 'v-lbl');
      const art = app.el('div', 'art');
      lbl.append(art);
      vin.append(lbl);

      const spk = app.el('div', 'spokes');
      const ANGS = [-34, -17, 0, 17, 34];
      const rayEls = ANGS.map((deg, idx) => {
        const d = app.el('div', `spoke${idx === 2 ? ' active' : ''}`);
        d.style.transform = `rotate(${deg}deg)`;
        const sp = app.el('span');
        d.append(sp);
        spk.append(d);
        return { d, sp, deg };
      });

      const tb = app.el('div', 'top-bar'), wb = app.el('div', 'w-btns');
      wb.append(app.btn('stage'), app.btn('close'));
      tb.append(app.el('span', 'plat', 'Spotify'), wb);

      const hc = app.el('div', 'head-card');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one');
      hc.append(title, artist);

      const pod = app.el('div', 'pod'), sr = app.el('div', 's-row');
      const tPos = app.el('span', 'tm num'), tDur = app.el('span', 'tm num');
      const sb = app.drag(app.el('div', 's-bar'));
      const sg = app.el('div', 's-groove'); sg.append(app.el('div', 's-fill'));
      sb.append(sg, app.el('div', 's-head'));
      sr.append(tPos, sb, tDur);

      const cr = app.el('div', 'c-row');
      const vw = app.el('div', 'v-wrap'), vb = app.vol(app.el('div', 'v-bar'));
      const vr = app.el('div', 'v-rail'); vr.append(app.el('div', 'v-fill'));
      vb.append(vr);
      vw.append(app.icon('volume'), vb);
      cr.append(app.btn('prev'), app.btn('play'), app.btn('next'), app.btn('like'), vw);
      pod.append(sr, cr);

      pl.append(vin, app.el('div', 'loupe'), spk, tb, hc, pod);
      grv.append(pl);
      root.append(grv);

      let spin = 0, lastStep = -1, history = ['', '', '', '', ''];
      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          tPos.textContent = app.fmt(s.pos);
          tDur.textContent = app.fmt(s.dur);
          grv.style.setProperty('--p', clamp(s.pos / (s.dur || 1), 0, 1).toFixed(4));
          grv.style.setProperty('--v', s.volume.toFixed(4));
          const step = Math.floor(s.pos / 5);
          if (step !== lastStep || rayEls[2].sp.textContent !== s.line) {
            lastStep = step;
            history = [s.nextLine, s.line, s.line, s.nextLine, s.line];
            rayEls[0].sp.textContent = s.nextLine;
            rayEls[1].sp.textContent = history[1];
            rayEls[2].sp.textContent = s.line;
            rayEls[3].sp.textContent = s.nextLine;
            rayEls[4].sp.textContent = s.line;
          }
          pl.querySelector('.loupe').style.visibility = s.line ? '' : 'hidden'; // no words, no frame
        },
        frame(a, time, dt) {
          if (app.s.playing && !reduced.matches) {
            spin = (spin + dt * 38) % 360;
            art.style.transform = `rotate(${spin.toFixed(1)}deg)`;
          }
          const frac = ((app.s.pos % 5) / 5);
          const drift = (0.5 - frac) * 4;
          rayEls.forEach((r, idx) => {
            r.d.style.transform = `rotate(${(r.deg + drift).toFixed(2)}deg)`;
            r.d.style.opacity = idx === 2 ? '1' : idx === 1 || idx === 3 ? '0.72' : '0.4';
          });
        },
      };
    },
  });

  // 4. Розмиті кольори — four colour fields of the cover slowly flow in an organic prism; thin type, song waveform seek bar
  const PLEX_W = Array.from({ length: 46 }, (_, i) => 0.18 + 0.82 * Math.abs(Math.sin(i * 0.44 + 0.5) * Math.cos(i * 0.17 - 0.2) + 0.22 * Math.cos(i * 1.1)));

  add({
    name: 'Розмиті кольори', from: ['Plexamp', 'https://www.plex.tv/plexamp/'],
    from: ['Plexamp', 'https://www.plex.tv/plexamp/'],
    css: `
      .plx{position:relative;width:348px;height:334px;border-radius:46px / 54px;overflow:hidden;background:#12131b;box-shadow:var(--sh-high),inset 1.5px 1.5px 0 rgba(255,255,255,.36),inset -1.5px -1.5px 0 rgba(0,0,0,.6)}
      .mesh-cv{position:absolute;inset:-24px;width:396px;height:382px;filter:blur(22px) saturate(1.38) brightness(.72);pointer-events:none}
      .veil{position:absolute;inset:0;pointer-events:none;background:var(--tx-grain),radial-gradient(ellipse at 25% 15%,rgba(255,255,255,.12),transparent 55%),linear-gradient(180deg,rgba(10,11,18,.26) 0%,rgba(10,11,18,.48) 56%,rgba(8,9,15,.78) 100%)}
      .in{position:relative;z-index:2;height:100%;padding:16px 22px 16px;display:flex;flex-direction:column;justify-content:space-between}
      .top{display:flex;align-items:center;justify-content:space-between}
      .plat{font:300 12px/1 var(--f-show);letter-spacing:.04em;color:rgba(255,255,255,.88)}
      .w-btns{display:flex;gap:4px}
      .w-btns .b{width:27px;height:27px;border-radius:50%;background:rgba(255,255,255,.1);color:#f3f5fc}
      .w-btns .b:hover{background:rgba(255,255,255,.22)}
      .w-btns .b svg{width:13px;height:13px}
      .hero{display:flex;align-items:center;gap:14px;min-width:0}
      .p-art{width:80px;height:80px;border-radius:18px;box-shadow:0 12px 26px rgba(0,0,0,.48),inset 0 0 0 1px rgba(255,255,255,.3)}
      .tx{flex:1;min-width:0}
      .title{font:300 20px/1.16 var(--f-show);letter-spacing:-.01em;color:#fff}
      .artist{font:300 13px/1.25 var(--f-show);color:rgba(240,243,252,.84);margin-top:3px}
      .lyric{font:300 12px/1.3 var(--f-show);color:rgba(235,239,252,.78);margin-top:5px}
      /* Symmetrical song waveform seek bar */
      .wf-row{display:flex;align-items:center;gap:9px}
      .tm{font:300 11.5px/1 var(--f-mono);color:rgba(255,255,255,.86)}
      .wf-hit{position:relative;flex:1;height:42px;display:flex;align-items:center;gap:2px}
      .wf-hit i{flex:1;border-radius:2px;background:rgba(255,255,255,.24);pointer-events:none;transition:background .12s}
      .wf-hit i.on{background:#fff;box-shadow:0 0 8px color-mix(in srgb,var(--accent) 70%,transparent)}
      .wf-hit i.head{background:var(--accent)}
      .bot{display:flex;align-items:center;justify-content:space-between;gap:10px}
      .c-grp{display:flex;align-items:center;gap:7px}
      .c-grp .b{width:31px;height:31px;border-radius:50%;background:rgba(255,255,255,.11);color:#fff;box-shadow:inset 0 1px 0 rgba(255,255,255,.22)}
      .c-grp .b:hover{background:rgba(255,255,255,.24)}
      .c-grp .b.play{width:46px;height:34px;border-radius:17px;background:#fff;color:#111218;box-shadow:0 4px 14px rgba(0,0,0,.38)}
      .liked .c-grp .like svg{fill:var(--accent);stroke:var(--accent)}
      .v-grp{display:flex;align-items:center;gap:6px;width:92px;color:rgba(255,255,255,.85)}
      .v-grp svg.i{width:14px;height:14px;flex:none}
      .v-bar{position:relative;flex:1;height:16px;display:flex;align-items:center}
      .v-rail{width:100%;height:4px;border-radius:2px;background:rgba(255,255,255,.22);overflow:hidden}
      .v-fill{height:100%;width:calc(var(--v,.6)*100%);background:#fff}
    `,
    mount(root, app) {
      const box = app.el('div', 'plx');
      const cv = app.el('canvas', 'mesh-cv'); cv.width = 96; cv.height = 96;
      const g = cv.getContext('2d');
      const coverImg = new Image();
      let lastSrc = '';

      const inn = app.el('div', 'in'), top = app.el('div', 'top'), wb = app.el('div', 'w-btns');
      wb.append(app.btn('stage'), app.btn('close'));
      top.append(app.el('span', 'plat', 'Spotify'), wb);

      const hero = app.el('div', 'hero'), tx = app.el('div', 'tx');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one'), lyric = app.el('div', 'lyric one');
      tx.append(title, artist, lyric);
      hero.append(app.el('div', 'art p-art'), tx);

      const wr = app.el('div', 'wf-row'), tPos = app.el('span', 'tm num'), tDur = app.el('span', 'tm num');
      const wh = app.drag(app.el('div', 'wf-hit'));
      const bars = PLEX_W.map((h) => {
        const b = app.el('i');
        b.style.height = `${Math.max(6, Math.round(h * 38))}px`;
        wh.append(b);
        return { el: b, h };
      });
      wr.append(tPos, wh, tDur);

      const bot = app.el('div', 'bot'), cg = app.el('div', 'c-grp');
      cg.append(app.btn('like'), app.btn('prev'), app.btn('play'), app.btn('next'));
      const vg = app.el('div', 'v-grp'), vb = app.vol(app.el('div', 'v-bar'));
      const vr = app.el('div', 'v-rail'); vr.append(app.el('div', 'v-fill'));
      vb.append(vr);
      vg.append(app.icon('volume'), vb);
      bot.append(cg, vg);

      inn.append(top, hero, wr, bot);
      box.append(cv, app.el('div', 'veil'), inn);
      root.append(box);

      const drawFields = (time, a) => {
        g.fillStyle = app.t.accent || '#3a4266';
        g.fillRect(0, 0, 96, 96);
        if (coverImg.complete && coverImg.naturalWidth > 0) {
          const sw = coverImg.naturalWidth / 2, sh = coverImg.naturalHeight / 2;
          const quads = [[0, 0], [sw, 0], [0, sh], [sw, sh]];
          for (let q = 0; q < 4; q++) {
            const ang = time * (0.32 + q * 0.09) + q * 1.57;
            const boost = app.s.playing ? 1 + a.bass * 0.14 : 1;
            const dx = 18 + Math.cos(ang) * 20, dy = 18 + Math.sin(ang * 1.15) * 20;
            g.globalAlpha = q === 0 ? 1 : 0.72;
            g.drawImage(coverImg, quads[q][0], quads[q][1], sw, sh, dx - 16, dy - 16, 76 * boost, 76 * boost);
          }
          g.globalAlpha = 1;
        }
      };

      return {
        state(s, t) {
          if (t.art !== lastSrc) { lastSrc = t.art; coverImg.src = t.art; }
          title.textContent = t.title;
          artist.textContent = t.artist;
          lyric.textContent = s.line;
          tPos.textContent = app.fmt(s.pos);
          tDur.textContent = app.fmt(s.dur);
          box.style.setProperty('--v', s.volume.toFixed(4));
          const p = clamp(s.pos / (s.dur || 1), 0, 1);
          const cur = Math.min(bars.length - 1, Math.floor(p * bars.length));
          bars.forEach((b, idx) => {
            b.el.classList.toggle('on', idx < cur);
            b.el.classList.toggle('head', idx === cur);
          });
          drawFields(0, app.a);
        },
        frame(a, time) {
          if (!reduced.matches) drawFields(time, a);
        },
      };
    },
  });

  // 5. Картка з диском — low white ceramic card; giant round cover towers out of the top-left and turns, info drawer slides up on play
  add({
    name: 'Картка з диском', from: ['minimal-player', 'https://github.com/alikinvv/minimal-player'],
    from: ['minimal-player', 'https://github.com/alikinvv/minimal-player'],
    css: `
      .mp{position:relative;width:392px;height:262px}
      /* Info drawer rising out of the top slot of the white card on play */
      .drawer{position:absolute;left:156px;right:14px;top:18px;height:112px;border-radius:14px 14px 0 0;background:var(--tx-metal),linear-gradient(180deg,#252833,#181a22);color:#f5f6fc;padding:9px 12px 16px 32px;box-shadow:0 8px 20px rgba(0,0,0,.35),inset 0 1px 0 rgba(255,255,255,.22);z-index:1;transition:transform .38s cubic-bezier(.2,.85,.25,1)}
      .paused .drawer{transform:translateY(22px)}
      .d-top{display:flex;align-items:center;justify-content:space-between;margin-bottom:4px}
      .plat{display:inline-flex;align-items:center;gap:5px;font:650 11px/1 var(--f-show);color:var(--accent)}
      .plat::before{content:"";width:6px;height:6px;border-radius:50%;background:var(--accent)}
      .paused .plat::before{opacity:.35}
      .w-btns{display:flex;gap:3px}
      .w-btns .b{width:26px;height:26px;border-radius:6px;color:#cfd4e4}
      .w-btns .b:hover{background:rgba(255,255,255,.14)}
      .w-btns .b svg{width:13px;height:13px}
      .title{font:700 14.5px/1.18 var(--f-show);color:#fff}
      .artist{font:400 12px/1.2 "Segoe UI",sans-serif;color:#b2b8ca;margin-top:2px}
      .lyric{font:italic 11.5px/1.25 var(--f-book);color:#dadfeb;margin-top:4px}
      .paused .lyric{opacity:0}
      /* Low white ceramic card */
      .card{position:absolute;left:0;right:0;bottom:8px;height:132px;border-radius:18px;background:var(--tx-plaster),linear-gradient(175deg,#fbfaf7,#e6e3dc);color:#1a1b22;box-shadow:0 16px 32px rgba(0,0,0,.32),0 0 0 1px rgba(25,26,34,.12),inset 0 1.5px 0 #fff,inset 0 -3px 0 #cac6bc;z-index:2;padding:14px 16px 12px 182px;display:flex;flex-direction:column;justify-content:space-between}
      .card::before{content:"";position:absolute;left:152px;right:12px;top:0;height:4px;border-radius:0 0 3px 3px;background:#15161d;opacity:.55}
      /* Giant round cover standing far above the low card */
      .disc-well{position:absolute;left:12px;bottom:34px;width:160px;height:160px;border-radius:50%;z-index:4;padding:5px;background:radial-gradient(circle at 32% 26%,#fff,#d2cfc7);box-shadow:0 14px 28px rgba(0,0,0,.38),inset 0 1.5px 0 #fff}
      .disc{position:relative;width:100%;height:100%;border-radius:50%;overflow:hidden;box-shadow:inset 0 0 0 2px rgba(0,0,0,.28)}
      .disc .art{width:100%;height:100%;border-radius:50%}
      .disc-glare{position:absolute;inset:0;border-radius:50%;pointer-events:none;background:var(--tx-dust),conic-gradient(from 32deg,transparent 0 10%,rgba(255,255,255,.32) 16%,transparent 23% 58%,rgba(255,255,255,.22) 64%,transparent 72%)}
      .hub{position:absolute;left:50%;top:50%;width:30px;height:30px;margin:-15px;border-radius:50%;background:radial-gradient(circle,#f5f4f0 0 5px,#242630 5.5px 10px,rgba(255,255,255,.72) 10.5px);box-shadow:0 2px 5px rgba(0,0,0,.35);pointer-events:none}
      .c-row{display:flex;align-items:center;gap:6px}
      .c-row .b{width:32px;height:32px;border-radius:10px;background:linear-gradient(180deg,#fff,#dedbd3);color:#1d1e26;box-shadow:0 2.5px 0 #b8b4aa,0 4px 7px rgba(0,0,0,.15),inset 0 1px 0 #fff}
      .c-row .b:hover{background:#fff}
      .c-row .b:active{transform:translateY(2px);box-shadow:0 .5px 0 #b8b4aa}
      .c-row .b.play{width:42px;height:36px;background:linear-gradient(180deg,#262833,#14151c);color:#fff;box-shadow:0 2.5px 0 #08090d,0 5px 10px rgba(0,0,0,.28)}
      .liked .c-row .like svg{fill:#d9304f;stroke:#d9304f}
      .v-row{display:flex;align-items:center;gap:6px;color:#555866}
      .v-row svg.i{width:14px;height:14px;flex:none}
      .v-bar{position:relative;flex:1;height:16px;display:flex;align-items:center}
      .v-groove{width:100%;height:4.5px;border-radius:3px;background:#cbc7be;box-shadow:inset 0 1px 2px rgba(0,0,0,.28);overflow:hidden}
      .v-fill{height:100%;width:calc(var(--v,.6)*100%);background:#262833}
      .s-row{position:absolute;left:16px;right:16px;bottom:10px;display:flex;align-items:center;gap:8px}
      .tm{font:600 11px/1 var(--f-mono);color:#525563}
      .s-bar{position:relative;flex:1;height:16px;display:flex;align-items:center}
      .s-groove{width:100%;height:5px;border-radius:3px;background:#cbc7be;box-shadow:inset 0 1px 2px rgba(0,0,0,.32);overflow:hidden}
      .s-fill{height:100%;width:calc(var(--p,0)*100%);background:linear-gradient(90deg,#1f212b,var(--accent))}
      .s-cap{position:absolute;left:calc(var(--p,0)*100%);width:14px;height:10px;margin-left:-7px;border-radius:3px;background:#1f212b;box-shadow:0 1px 4px rgba(0,0,0,.35),inset 0 1px 0 rgba(255,255,255,.35)}
    `,
    mount(root, app) {
      const mp = app.el('div', 'mp');
      const dr = app.el('div', 'drawer'), dt = app.el('div', 'd-top'), wb = app.el('div', 'w-btns');
      wb.append(app.btn('stage'), app.btn('close'));
      dt.append(app.el('span', 'plat', 'Spotify'), wb);
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one'), lyric = app.el('div', 'lyric one');
      dr.append(dt, title, artist, lyric);

      const dw = app.el('div', 'disc-well'), dc = app.el('div', 'disc'), art = app.el('div', 'art');
      dc.append(art, app.el('div', 'disc-glare'), app.el('div', 'hub'));
      dw.append(dc);

      const card = app.el('div', 'card');
      const cr = app.el('div', 'c-row');
      cr.append(app.btn('prev'), app.btn('play'), app.btn('next'), app.btn('like'));
      const vr = app.el('div', 'v-row'), vb = app.vol(app.el('div', 'v-bar'));
      const vg = app.el('div', 'v-groove'); vg.append(app.el('div', 'v-fill'));
      vb.append(vg);
      vr.append(app.icon('volume'), vb);

      const sr = app.el('div', 's-row'), tPos = app.el('span', 'tm num'), tDur = app.el('span', 'tm num');
      const sb = app.drag(app.el('div', 's-bar'));
      const sg = app.el('div', 's-groove'); sg.append(app.el('div', 's-fill'));
      sb.append(sg, app.el('div', 's-cap'));
      sr.append(tPos, sb, tDur);
      card.append(cr, vr, app.el('div', '', ''), sr);

      mp.append(dr, card, dw);
      root.append(mp);

      let turn = 0, vel = 0;
      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          lyric.textContent = s.line;
          tPos.textContent = app.fmt(s.pos);
          tDur.textContent = app.fmt(s.dur);
          mp.style.setProperty('--p', clamp(s.pos / (s.dur || 1), 0, 1).toFixed(4));
          mp.style.setProperty('--v', s.volume.toFixed(4));
        },
        frame(a, time, dtSec) {
          vel += ((app.s.playing && !reduced.matches ? 1 : 0) - vel) * Math.min(1, dtSec * 3.5);
          if (vel > 0.002) {
            turn = (turn + dtSec * 72 * vel) % 360;
            art.style.transform = `rotate(${turn.toFixed(2)}deg)`;
          }
        },
      };
    },
  });

  // 6. Сторіс — tall narrow vertical poster with a live looping drawn twilight-city canvas scene behind a tilted song sticker
  add({
    name: 'Сторіс', from: ['Spotify Canvas', 'https://www.spotify.com'],
    from: ['Spotify Canvas', 'https://www.spotify.com'],
    css: `
      .story{position:relative;width:222px;height:338px;border-radius:26px;overflow:hidden;background:#0d0f1a;box-shadow:var(--sh-high),0 0 0 3px #232634,inset 0 1px 0 rgba(255,255,255,.32)}
      .scene-cv{position:absolute;inset:0;width:222px;height:338px;pointer-events:none}
      .grain{position:absolute;inset:0;pointer-events:none;background:var(--tx-grain),linear-gradient(180deg,rgba(8,10,18,.52) 0%,transparent 24%,transparent 74%,rgba(8,10,18,.78) 100%)}
      .top-hud{position:absolute;left:11px;right:11px;top:9px;z-index:4;display:flex;flex-direction:column;gap:5px}
      .seg-bar{position:relative;height:14px;display:flex;align-items:center}
      .seg-rail{width:100%;height:3.5px;border-radius:2px;background:rgba(255,255,255,.28);overflow:hidden}
      .seg-fill{height:100%;width:calc(var(--p,0)*100%);background:#fff}
      .seg-dot{position:absolute;left:calc(var(--p,0)*100%);width:9px;height:9px;margin-left:-4.5px;border-radius:50%;background:#fff;box-shadow:0 1px 4px rgba(0,0,0,.6)}
      .hud-row{display:flex;align-items:center;justify-content:space-between}
      .plat{display:inline-flex;align-items:center;gap:5px;font:650 11px/1 var(--f-show);color:#fff}
      .plat::before{content:"";width:7px;height:7px;border-radius:50%;background:var(--accent)}
      .tms{font:600 10.5px/1 var(--f-mono);color:rgba(255,255,255,.85)}
      .w-btns{display:flex;gap:3px}
      .w-btns .b{width:26px;height:26px;border-radius:50%;background:rgba(12,14,22,.55);color:#fff}
      .w-btns .b:hover{background:rgba(12,14,22,.82)}
      .w-btns .b svg{width:13px;height:13px}
      /* Die-cut tilted song sticker over the animated scene */
      .sticker{position:absolute;left:16px;top:68px;width:166px;padding:9px 9px 10px;border-radius:12px;background:var(--tx-paper),linear-gradient(160deg,#fbfaf6,#ebe6da);color:#171820;box-shadow:0 14px 28px rgba(0,0,0,.55),0 0 0 3px #fff;transform:rotate(-2.4deg);z-index:3}
      .st-art{width:148px;height:94px;border-radius:7px;box-shadow:inset 0 0 0 1px rgba(0,0,0,.15)}
      .title{margin-top:7px;font:750 13.5px/1.18 var(--f-show);color:#14151c}
      .artist{font:500 11.5px/1.2 "Segoe UI",sans-serif;color:#595b69;margin-top:1px}
      .lyric{margin-top:5px;padding-top:4px;border-top:1px dashed rgba(25,26,34,.2);font:italic 11px/1.22 var(--f-book);color:#2d2f3a}
      /* Right edge hardware-style volume HUD */
      .v-hud{position:absolute;right:8px;top:94px;width:24px;height:96px;border-radius:12px;background:rgba(12,14,22,.66);box-shadow:inset 0 1px 0 rgba(255,255,255,.22),0 4px 10px rgba(0,0,0,.4);z-index:4;display:flex;flex-direction:column;align-items:center;padding:6px 0;gap:4px;color:#fff}
      .v-hud svg.i{width:12px;height:12px}
      .v-hit{position:relative;flex:1;width:18px;display:flex;justify-content:center}
      .v-rail{width:4px;height:100%;border-radius:2px;background:rgba(255,255,255,.24);position:relative;overflow:hidden}
      .v-fill{position:absolute;left:0;right:0;bottom:0;height:calc(var(--v,.6)*100%);background:var(--accent)}
      /* Bottom story dock */
      .dock{position:absolute;left:12px;right:12px;bottom:11px;height:44px;border-radius:22px;background:rgba(14,16,25,.82);box-shadow:inset 0 1px 0 rgba(255,255,255,.22),0 6px 16px rgba(0,0,0,.5);z-index:4;display:flex;align-items:center;justify-content:space-evenly;padding:0 6px}
      .dock .b{width:30px;height:30px;border-radius:50%;color:#eef1fa}
      .dock .b:hover{background:rgba(255,255,255,.15)}
      .dock .b.play{width:38px;height:38px;background:var(--accent);color:#101218;box-shadow:0 2px 8px rgba(0,0,0,.45)}
      .liked .dock .like svg{fill:var(--accent);stroke:var(--accent)}
    `,
    mount(root, app) {
      const box = app.el('div', 'story');
      const cv = app.el('canvas', 'scene-cv'); cv.width = 222; cv.height = 338;
      const g = cv.getContext('2d');

      const th = app.el('div', 'top-hud');
      const sb = app.drag(app.el('div', 'seg-bar'));
      const sr = app.el('div', 'seg-rail'); sr.append(app.el('div', 'seg-fill'));
      sb.append(sr, app.el('div', 'seg-dot'));
      const hr = app.el('div', 'hud-row'), tms = app.el('span', 'tms num'), wb = app.el('div', 'w-btns');
      wb.append(app.btn('stage'), app.btn('close'));
      hr.append(app.el('span', 'plat', 'Spotify'), tms, wb);
      th.append(sb, hr);

      const stk = app.el('div', 'sticker');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one'), lyric = app.el('div', 'lyric one');
      stk.append(app.el('div', 'art st-art'), title, artist, lyric);

      const vh = app.el('div', 'v-hud'), vt = app.vol(app.el('div', 'v-hit'), vertFrom);
      const vr = app.el('div', 'v-rail'); vr.append(app.el('div', 'v-fill'));
      vt.append(vr);
      vh.append(vt, app.icon('volume'));

      const dk = app.el('div', 'dock');
      dk.append(app.btn('like'), app.btn('prev'), app.btn('play'), app.btn('next'));

      box.append(cv, app.el('div', 'grain'), th, stk, vh, dk);
      root.append(box);

      let scroll = 0;
      const paint = (a, time) => {
        const ac = app.t.accent || '#ff6f9c';
        const sky = g.createLinearGradient(0, 0, 0, 338);
        sky.addColorStop(0, '#0e1326');
        sky.addColorStop(0.55, '#1d2140');
        sky.addColorStop(1, '#10121e');
        g.fillStyle = sky;
        g.fillRect(0, 0, 222, 338);

        // Glowing moon/sun disc behind sticker & distant parallax skyline
        g.globalAlpha = 0.35 + (app.s.playing ? a.pulse * 0.25 : 0);
        g.fillStyle = ac;
        g.beginPath(); g.arc(172, 66, 32 + (app.s.playing ? a.bass * 7 : 0), 0, Math.PI * 2); g.fill();
        g.globalAlpha = 1;

        // Parallax city towers scrolling past at the bottom
        for (let layer = 0; layer < 2; layer++) {
          const sp = layer ? 28 : 14, base = layer ? 298 : 272;
          g.fillStyle = layer ? '#0b0d17' : '#161a2e';
          for (let k = -1; k < 7; k++) {
            const id = Math.floor((scroll * sp) / 42) + k;
            const x = k * 42 - ((scroll * sp) % 42);
            const h = 36 + ((Math.abs(id * 37 + layer * 19)) % 68);
            g.fillRect(x, base - h, 36, h + 70);
            if (layer && id % 2 === 0) {
              g.fillStyle = ac;
              g.globalAlpha = 0.55;
              for (let wy = base - h + 8; wy < base - 10; wy += 11) {
                g.fillRect(x + 7, wy, 5, 5);
                g.fillRect(x + 20, wy, 5, 5);
              }
              g.globalAlpha = 1;
              g.fillStyle = '#0b0d17';
            }
          }
        }
        // Floating light motes
        g.fillStyle = '#fff';
        for (let m = 0; m < 12; m++) {
          const mx = (m * 31 + scroll * (18 + (m % 3) * 7)) % 222;
          const my = (280 - ((time * 22 + m * 29) % 260));
          g.globalAlpha = 0.25 + 0.45 * ((m % 3) / 2);
          g.beginPath(); g.arc(mx, my, 1.3 + (m % 2) * 0.8, 0, Math.PI * 2); g.fill();
        }
        g.globalAlpha = 1;
      };

      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          lyric.textContent = s.line;
          tms.textContent = `${app.fmt(s.pos)}/${app.fmt(s.dur)}`;
          box.style.setProperty('--p', clamp(s.pos / (s.dur || 1), 0, 1).toFixed(4));
          box.style.setProperty('--v', s.volume.toFixed(4));
          paint(app.a, 0);
        },
        frame(a, time, dt) {
          if (!reduced.matches) scroll += dt * (app.s.playing ? 1 + a.level * 0.8 : 0.15);
          paint(a, time);
        },
      };
    },
  });

  // 7. Примітки до тексту — cream page of lyrics with yellow marker highlight + dark hanging side-note card which is the player
  add({
    name: 'Примітки до тексту', from: ['Genius', 'https://genius.com'],
    from: ['Genius', 'https://genius.com'],
    css: `
      .gen{position:relative;width:396px;height:324px}
      /* Left printed lyric sheet */
      .page{position:absolute;left:4px;top:6px;width:248px;height:310px;border-radius:4px;background:var(--tx-paper),linear-gradient(175deg,#f8f5ec,#eae4d4);color:#191816;padding:14px 18px 13px 16px;box-shadow:0 14px 28px rgba(0,0,0,.34),0 0 0 1px rgba(35,30,22,.18),inset 0 1px 0 #fff;transform:rotate(-1deg);display:flex;flex-direction:column;justify-content:space-between;z-index:1}
      .p-head{border-bottom:2px solid #191816;padding-bottom:6px}
      .plat{font:750 11px/1 var(--f-mono);color:#191816;background:#ffe84a;padding:2px 6px;display:inline-block;margin-bottom:5px}
      .title{font:700 15px/1.18 var(--f-book);color:#141311}
      .artist{font:italic 12px/1.2 var(--f-book);color:#5a544a;margin-top:1px}
      .stanza{display:flex;flex-direction:column;gap:8px;padding-right:34px}
      .ghost-ln{height:6px;border-radius:3px;background:rgba(30,26,20,.13)}
      .ghost-ln.w1{width:76%}.ghost-ln.w2{width:62%}.ghost-ln.w3{width:70%}
      .hi-box{position:relative;padding:3px 6px;margin-left:-4px;background:linear-gradient(90deg,#ffe84a var(--q,100%),#fff39e var(--q,100%));box-shadow:2px 2px 0 rgba(25,24,22,.12);clip-path:polygon(1% 4%,99% 0,100% 94%,0 100%)}
      .lyric{font:700 13.5px/1.3 var(--f-book);color:#141311}
      .next-lyr{font:400 12px/1.28 var(--f-book);color:#585248}
      .p-foot{margin-right:42px;padding-top:7px;border-top:1px solid rgba(25,24,22,.2);display:flex;align-items:center;gap:6px}
      .tm{font:600 10.5px/1 var(--f-mono);color:#4d473e}
      .p-seek{position:relative;flex:1;height:16px;display:flex;align-items:center}
      .p-rail{width:100%;height:3.5px;background:rgba(25,24,22,.2);border-radius:2px;overflow:hidden}
      .p-fill{height:100%;width:calc(var(--p,0)*100%);background:#191816}
      .p-flag{position:absolute;left:calc(var(--p,0)*100%);width:10px;height:13px;margin-left:-5px;background:#ffe84a;border:1.5px solid #191816}
      /* Hanging dark annotation player card on the right */
      .note{position:absolute;right:2px;top:48px;width:194px;height:242px;border-radius:10px;background:var(--tx-grain),linear-gradient(165deg,#23242d,#13141a);color:#f5f6fa;padding:10px 12px 12px;box-shadow:0 18px 34px rgba(0,0,0,.55),0 0 0 1.5px #ffe84a,inset 0 1px 0 rgba(255,255,255,.2);z-index:3;display:flex;flex-direction:column;justify-content:space-between}
      .note::before{content:"";position:absolute;left:-11px;top:88px;width:11px;height:18px;background:#ffe84a;clip-path:polygon(100% 0,0 50%,100% 100%)}
      .n-top{display:flex;align-items:flex-start;justify-content:space-between;gap:8px}
      .n-art{width:88px;height:88px;border-radius:6px;box-shadow:0 6px 14px rgba(0,0,0,.5),0 0 0 2px #ffe84a}
      .n-win{display:flex;gap:4px}
      .n-win .b{width:26px;height:26px;border-radius:6px;background:rgba(255,255,255,.09);color:#dfe2ee}
      .n-win .b:hover{background:rgba(255,255,255,.2)}
      .n-win .b svg{width:13px;height:13px}
      .n-btns{display:flex;align-items:center;justify-content:space-between;gap:5px}
      .n-btns .b{width:32px;height:32px;border-radius:8px;background:linear-gradient(180deg,#343746,#1e2029);color:#f2f4fa;box-shadow:0 2px 0 #0b0c10,inset 0 1px 0 rgba(255,255,255,.2)}
      .n-btns .b:hover{background:#404457}
      .n-btns .b.play{width:46px;height:36px;background:#ffe84a;color:#14151a;box-shadow:0 2.5px 0 #9e8c18}
      .liked .n-btns .like svg{fill:#ffe84a;stroke:#ffe84a}
      .v-row{display:flex;align-items:center;gap:7px;color:#c2c6d6}
      .v-row svg.i{width:14px;height:14px;flex:none}
      .v-bar{position:relative;flex:1;height:16px;display:flex;align-items:center}
      .v-rail{width:100%;height:4.5px;border-radius:3px;background:#0b0c10;box-shadow:inset 0 1px 2px #000;overflow:hidden}
      .v-fill{height:100%;width:calc(var(--v,.6)*100%);background:#ffe84a}
      .n-rule{height:3px;border-radius:2px;background:linear-gradient(90deg,#ffe84a,var(--accent));opacity:var(--br,.8)}
    `,
    mount(root, app) {
      const gen = app.el('div', 'gen');
      const pg = app.el('div', 'page'), ph = app.el('div', 'p-head');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one');
      ph.append(app.el('span', 'plat', 'Spotify'), title, artist);

      const stz = app.el('div', 'stanza'), hb = app.el('div', 'hi-box');
      const lyric = app.el('div', 'lyric'), nxt = app.el('div', 'next-lyr one');
      hb.append(lyric);
      stz.append(app.el('div', 'ghost-ln w1'), app.el('div', 'ghost-ln w2'), hb, nxt, app.el('div', 'ghost-ln w3'));

      const pf = app.el('div', 'p-foot'), tPos = app.el('span', 'tm num'), tDur = app.el('span', 'tm num');
      const ps = app.drag(app.el('div', 'p-seek'));
      const pr = app.el('div', 'p-rail'); pr.append(app.el('div', 'p-fill'));
      ps.append(pr, app.el('div', 'p-flag'));
      pf.append(tPos, ps, tDur);
      pg.append(ph, stz, pf);

      const nt = app.el('div', 'note'), ntop = app.el('div', 'n-top'), nw = app.el('div', 'n-win');
      nw.append(app.btn('stage'), app.btn('close'));
      ntop.append(app.el('div', 'art n-art'), nw);

      const nb = app.el('div', 'n-btns');
      nb.append(app.btn('prev'), app.btn('play'), app.btn('next'), app.btn('like'));

      const vrw = app.el('div', 'v-row'), vb = app.vol(app.el('div', 'v-bar'));
      const vrl = app.el('div', 'v-rail'); vrl.append(app.el('div', 'v-fill'));
      vb.append(vrl);
      vrw.append(app.icon('volume'), vb);

      nt.append(ntop, app.el('div', 'n-rule'), nb, vrw);
      gen.append(pg, nt);
      root.append(gen);

      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          lyric.textContent = s.line;
          nxt.textContent = s.nextLine;
          tPos.textContent = app.fmt(s.pos);
          tDur.textContent = app.fmt(s.dur);
          gen.style.setProperty('--p', clamp(s.pos / (s.dur || 1), 0, 1).toFixed(4));
          gen.style.setProperty('--v', s.volume.toFixed(4));
        },
        frame(a) {
          const q = clamp(((app.s.pos % 5) / 4.3) * 100, 12, 100);
          gen.style.setProperty('--q', `${q.toFixed(1)}%`);
          gen.style.setProperty('--br', (0.55 + (app.s.playing ? a.pulse * 0.45 : 0)).toFixed(2));
        },
      };
    },
  });

  // 8. Чек — till receipt with torn zigzag end printed out of a metal slot; songs as rows with minutes as prices, barcode seek
  const BAR_W = [2,1,3,1,1,2,3,1,2,1,1,3,2,1,2,2,1,3,1,2,1,3,2,1,1,2,3,1,2,1,3,1,2];

  add({
    name: 'Чек', from: ['Receiptify', 'https://receiptify.herokuapp.com'],
    from: ['Receiptify', 'https://receiptify.herokuapp.com'],
    css: `
      .till{position:relative;width:320px;height:338px;display:flex;flex-direction:column;align-items:center}
      /* Top metal thermal printer slot housing */
      .slot-box{position:relative;width:316px;height:46px;border-radius:10px;background:var(--tx-metal),linear-gradient(180deg,#373a45,#1b1d24);box-shadow:0 8px 18px rgba(0,0,0,.45),inset 0 1.5px 0 rgba(255,255,255,.28);z-index:3;padding:6px 10px 0;display:flex;align-items:flex-start;justify-content:space-between}
      .slot-mouth{position:absolute;left:20px;right:20px;bottom:4px;height:7px;border-radius:3px;background:#07080b;box-shadow:inset 0 2px 4px #000,0 1px 0 rgba(255,255,255,.18)}
      .s-left{display:flex;align-items:center;gap:6px}
      .led{width:7px;height:7px;border-radius:50%;background:var(--accent)}
      .paused .led{opacity:.3}
      .plat{font:700 11.5px/1 var(--f-mono);color:#eef0f6}
      /* Thumbwheel volume roller on the printer head */
      .v-roller{display:flex;align-items:center;gap:5px;color:#c2c6d4}
      .v-roller svg.i{width:13px;height:13px}
      .v-wheel{position:relative;width:62px;height:16px;border-radius:4px;background:repeating-linear-gradient(90deg,#4c5060 0 2px,#23252e 2px 5px);box-shadow:inset 0 1px 3px #000,0 1px 0 rgba(255,255,255,.2);overflow:hidden}
      .v-ind{position:absolute;left:0;top:0;bottom:0;width:calc(var(--v,.6)*100%);background:color-mix(in srgb,var(--accent) 58%,transparent);border-right:2px solid #fff}
      .w-btns{display:flex;gap:3px}
      .w-btns .b{width:26px;height:26px;border-radius:5px;color:#d6dae6}
      .w-btns .b:hover{background:rgba(255,255,255,.14)}
      .w-btns .b svg{width:13px;height:13px}
      /* Thermal paper receipt emerging from the slot with 16-tooth torn zigzag bottom */
      .paper-wrap{position:relative;width:270px;flex:1;margin-top:-6px;z-index:2;filter:drop-shadow(0 12px 18px rgba(0,0,0,.32))}
      .receipt{width:100%;height:100%;padding:12px 14px 18px;background:var(--tx-paper),linear-gradient(180deg,#dedad0 0%,#fbf9f3 14px,#f7f4ec 88%,#ece7da 100%);color:#191816;font-family:var(--f-mono);display:flex;flex-direction:column;justify-content:space-between;clip-path:polygon(0 0,100% 0,100% 96%,96.8% 100%,93.6% 96%,90.4% 100%,87.2% 96%,84% 100%,80.8% 96%,77.6% 100%,74.4% 96%,71.2% 100%,68% 96%,64.8% 100%,61.6% 96%,58.4% 100%,55.2% 96%,52% 100%,48.8% 96%,45.6% 100%,42.4% 96%,39.2% 100%,36% 96%,32.8% 100%,29.6% 96%,26.4% 100%,23.2% 96%,20% 100%,16.8% 96%,13.6% 100%,10.4% 96%,7.2% 100%,4% 96%,0 100%)}
      .r-head{display:flex;gap:10px;align-items:center;padding-bottom:7px;border-bottom:1.5px dashed rgba(25,24,22,.35)}
      .r-art{width:56px;height:56px;border-radius:3px;filter:contrast(1.08);box-shadow:0 0 0 1px rgba(25,24,22,.35)}
      .r-meta{flex:1;min-width:0}
      .title{font:700 13px/1.2 var(--f-mono);color:#141311}
      .artist{font:400 11px/1.2 var(--f-mono);color:#57524a;margin-top:2px}
      .lyric{font:400 11px/1.22 var(--f-mono);color:#2d2a25;margin-top:3px}
      /* Songs as rows with minutes as prices */
      .items{display:flex;flex-direction:column;gap:3px;padding:5px 0;border-bottom:1.5px dashed rgba(25,24,22,.35);font-size:11px}
      .it-row{display:grid;grid-template-columns:22px 1fr auto;gap:5px;align-items:baseline;color:#57524a}
      .it-row.cur{color:#111;font-weight:700;background:rgba(25,24,22,.08);margin:0 -4px;padding:1px 4px;border-radius:3px}
      /* Barcode as seek bar */
      .bc-wrap{display:flex;flex-direction:column;gap:2px}
      .barcode{position:relative;height:30px;display:flex;align-items:stretch;justify-content:space-between;padding:2px 0}
      .barcode i{background:#1b1a18;opacity:.26;pointer-events:none}
      .barcode i.on{opacity:.95}
      .laser{position:absolute;top:0;bottom:0;left:calc(var(--p,0)*100%);width:2.5px;margin-left:-1px;background:#d92b3a;pointer-events:none}
      .bc-nums{display:flex;justify-content:space-between;font:700 10.5px/1 var(--f-mono);color:#33302b}
      .stamps{display:flex;align-items:center;justify-content:space-between;padding-top:2px}
      .stamps .b{width:30px;height:27px;border-radius:4px;border:1.5px solid #24221e;color:#1d1b18;background:rgba(255,255,255,.45)}
      .stamps .b:hover{background:rgba(25,24,22,.1)}
      .stamps .b.play{width:48px;height:29px;background:#191816;color:#f7f4ec}
      .liked .stamps .like{border-color:#d92b3a;color:#d92b3a}
      .liked .stamps .like svg{fill:#d92b3a;stroke:#d92b3a}
    `,
    mount(root, app) {
      const till = app.el('div', 'till');
      const sb = app.el('div', 'slot-box'), sl = app.el('div', 's-left');
      sl.append(app.el('i', 'led'), app.el('span', 'plat', 'Spotify'));
      const vr = app.el('div', 'v-roller'), vw = app.vol(app.el('div', 'v-wheel'));
      vw.append(app.el('div', 'v-ind'));
      vr.append(app.icon('volume'), vw);
      const wb = app.el('div', 'w-btns');
      wb.append(app.btn('stage'), app.btn('close'));
      sb.append(sl, vr, wb, app.el('div', 'slot-mouth'));

      const pw = app.el('div', 'paper-wrap'), rec = app.el('div', 'receipt');
      const rh = app.el('div', 'r-head'), rm = app.el('div', 'r-meta');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one'), lyric = app.el('div', 'lyric one');
      rm.append(title, artist, lyric);
      rh.append(app.el('div', 'art r-art'), rm);

      const its = app.el('div', 'items');
      const rows = [0, 1, 2].map((k) => {
        const r = app.el('div', `it-row${k === 1 ? ' cur' : ''}`);
        const n = app.el('span', 'num', `0${k + 1}`), nm = app.el('span', 'one'), pr = app.el('span', 'num');
        r.append(n, nm, pr);
        its.append(r);
        return { nm, pr };
      });

      const bcw = app.el('div', 'bc-wrap'), bc = app.drag(app.el('div', 'barcode'));
      const bars = BAR_W.map((w) => {
        const b = app.el('i');
        b.style.width = `${w * 2}px`;
        bc.append(b);
        return b;
      });
      bc.append(app.el('div', 'laser'));
      const bcn = app.el('div', 'bc-nums num'), tPos = app.el('span'), tDur = app.el('span');
      bcn.append(tPos, tDur);
      bcw.append(bc, bcn);

      const st = app.el('div', 'stamps');
      st.append(app.btn('prev'), app.btn('play'), app.btn('next'), app.btn('like'));

      rec.append(rh, its, bcw, st);
      pw.append(rec);
      till.append(sb, pw);
      root.append(till);

      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          lyric.textContent = s.line;
          tPos.textContent = app.fmt(s.pos);
          tDur.textContent = app.fmt(s.dur);
          const nbr = [app.at(-1), t, app.at(1)];
          rows.forEach((r, idx) => {
            r.nm.textContent = nbr[idx].title;
            r.pr.textContent = app.fmt(nbr[idx].dur);
          });
          const p = clamp(s.pos / (s.dur || 1), 0, 1);
          till.style.setProperty('--p', p.toFixed(4));
          till.style.setProperty('--v', s.volume.toFixed(4));
          bars.forEach((b, i) => b.classList.toggle('on', (i + 0.5) / bars.length <= p));
        },
        frame(a) {
          if (!reduced.matches && app.s.playing) {
            rec.style.transform = `translateY(${(a.pulse * 1.8).toFixed(2)}px)`;
          } else {
            rec.style.transform = '';
          }
        },
      };
    },
  });

  // 9. Екран блокування — handheld lock screen: big thin song time, cover as wallpaper, frosted plate player below
  add({
    name: 'Екран блокування', from: ['NotchWave', 'https://github.com/AyushPandey218/NotchWave'],
    from: ['NotchWave', 'https://github.com/AyushPandey218/NotchWave'],
    css: `
      .phone{position:relative;width:254px;height:338px;border-radius:36px;padding:6px;background:var(--tx-metal),linear-gradient(145deg,#484c5c,#1a1c24 60%,#2c303e);box-shadow:var(--sh-high),inset 1px 1px 0 rgba(255,255,255,.42)}
      .phone::before{content:"";position:absolute;left:-3px;top:76px;width:3px;height:44px;border-radius:2px 0 0 2px;background:#3a3e4d}
      .phone::after{content:"";position:absolute;right:-3px;top:92px;width:3px;height:32px;border-radius:0 2px 2px 0;background:#3a3e4d}
      .scr{position:relative;width:100%;height:100%;border-radius:30px;overflow:hidden;background:#10121a}
      .wall{position:absolute;inset:0;background:var(--art) center/cover no-repeat}
      .scrim{position:absolute;inset:0;background:linear-gradient(180deg,rgba(8,10,16,.58) 0%,rgba(8,10,16,.24) 45%,rgba(8,10,16,.66) 100%);pointer-events:none}
      .status{position:relative;z-index:3;display:flex;align-items:center;justify-content:space-between;padding:8px 11px 0}
      .plat{font:600 11px/1 var(--f-show);color:#f3f5fc;text-shadow:0 1px 4px rgba(0,0,0,.6)}
      .earpiece{width:42px;height:5px;border-radius:3px;background:rgba(10,11,16,.75);box-shadow:inset 0 1px 2px #000}
      .w-btns{display:flex;gap:3px}
      .w-btns .b{width:26px;height:26px;border-radius:50%;background:rgba(12,14,20,.52);color:#fff}
      .w-btns .b:hover{background:rgba(12,14,20,.82)}
      .w-btns .b svg{width:13px;height:13px}
      /* Big thin lock-screen song clock */
      .clock-zone{position:relative;z-index:3;text-align:center;margin-top:4px;padding:0 12px}
      .big-time{font:200 50px/1 var(--f-show);letter-spacing:-.03em;color:#fff;text-shadow:0 4px 18px rgba(0,0,0,.55)}
      .sub-dur{margin-top:3px;font:500 11px/1.1 var(--f-mono);color:rgba(255,255,255,.82)}
      .lyric{margin-top:5px;font:500 11.5px/1.25 var(--f-show);color:#fff;text-shadow:0 1px 6px rgba(0,0,0,.75)}
      /* WPF-portable frosted glass plate below (blurred aligned wallpaper clone inside) */
      .frost{position:absolute;left:9px;right:9px;bottom:10px;height:142px;border-radius:22px;overflow:hidden;z-index:4;box-shadow:0 12px 26px rgba(0,0,0,.5),inset 1px 1px 0 rgba(255,255,255,.36),inset 0 -1px 0 rgba(0,0,0,.4)}
      .frost-bg{position:absolute;left:-9px;bottom:-10px;width:242px;height:326px;background:var(--art) center/cover no-repeat;filter:blur(18px) brightness(.48) saturate(1.35);transform:scale(1.08);pointer-events:none}
      .frost-in{position:relative;z-index:1;height:100%;padding:10px 12px 9px;background:var(--tx-grain),rgba(18,20,30,.46);display:flex;flex-direction:column;justify-content:space-between}
      .f-head{display:flex;align-items:center;gap:9px;min-width:0}
      .f-art{width:38px;height:38px;border-radius:9px;box-shadow:0 3px 8px rgba(0,0,0,.45),inset 0 0 0 1px rgba(255,255,255,.24)}
      .f-meta{flex:1;min-width:0}
      .title{font:700 13.5px/1.18 var(--f-show);color:#fff}
      .artist{font:400 11.5px/1.2 "Segoe UI",sans-serif;color:rgba(235,239,250,.8)}
      .f-head .like{width:28px;height:28px;border-radius:50%;color:#e5e8f4}
      .f-head .like:hover{background:rgba(255,255,255,.15)}
      .liked .f-head .like svg{fill:var(--accent);stroke:var(--accent)}
      .s-row{display:flex;align-items:center;gap:6px}
      .tm{font:600 10.5px/1 var(--f-mono);color:rgba(235,239,250,.8)}
      .s-bar{position:relative;flex:1;height:14px;display:flex;align-items:center}
      .s-rail{width:100%;height:4px;border-radius:2px;background:rgba(255,255,255,.24);overflow:hidden}
      .s-fill{height:100%;width:calc(var(--p,0)*100%);background:#fff}
      .s-dot{position:absolute;left:calc(var(--p,0)*100%);width:10px;height:10px;margin-left:-5px;border-radius:50%;background:#fff;box-shadow:0 1px 4px rgba(0,0,0,.6)}
      .f-bot{display:flex;align-items:center;justify-content:space-between;gap:6px}
      .tr-btns{display:flex;align-items:center;gap:6px}
      .tr-btns .b{width:30px;height:28px;border-radius:9px;color:#fff;background:rgba(255,255,255,.1)}
      .tr-btns .b:hover{background:rgba(255,255,255,.22)}
      .tr-btns .b.play{width:38px;height:30px;background:#fff;color:#11131a}
      .v-mini{display:flex;align-items:center;gap:5px;width:78px;color:rgba(240,243,252,.85)}
      .v-mini svg.i{width:13px;height:13px;flex:none}
      .v-bar{position:relative;flex:1;height:14px;display:flex;align-items:center}
      .v-rail{width:100%;height:3.5px;border-radius:2px;background:rgba(255,255,255,.24);overflow:hidden}
      .v-fill{height:100%;width:calc(var(--v,.6)*100%);background:var(--accent)}
    `,
    mount(root, app) {
      const ph = app.el('div', 'phone'), scr = app.el('div', 'scr');
      const st = app.el('div', 'status'), wb = app.el('div', 'w-btns');
      wb.append(app.btn('stage'), app.btn('close'));
      st.append(app.el('span', 'plat', 'Spotify'), app.el('i', 'earpiece'), wb);

      const cz = app.el('div', 'clock-zone');
      const bt = app.el('div', 'big-time num'), sd = app.el('div', 'sub-dur num'), lyric = app.el('div', 'lyric one');
      cz.append(bt, sd, lyric);

      const fr = app.el('div', 'frost'), fin = app.el('div', 'frost-in');
      const fh = app.el('div', 'f-head'), fm = app.el('div', 'f-meta');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one');
      fm.append(title, artist);
      fh.append(app.el('div', 'art f-art'), fm, app.btn('like'));

      const sr = app.el('div', 's-row'), tPos = app.el('span', 'tm num'), tDur = app.el('span', 'tm num');
      const sb = app.drag(app.el('div', 's-bar'));
      const srl = app.el('div', 's-rail'); srl.append(app.el('div', 's-fill'));
      sb.append(srl, app.el('div', 's-dot'));
      sr.append(tPos, sb, tDur);

      const fb = app.el('div', 'f-bot'), tb = app.el('div', 'tr-btns');
      tb.append(app.btn('prev'), app.btn('play'), app.btn('next'));
      const vm = app.el('div', 'v-mini'), vb = app.vol(app.el('div', 'v-bar'));
      const vrl = app.el('div', 'v-rail'); vrl.append(app.el('div', 'v-fill'));
      vb.append(vrl);
      vm.append(app.icon('volume'), vb);
      fb.append(tb, vm);

      fin.append(fh, sr, fb);
      fr.append(app.el('div', 'frost-bg'), fin);
      scr.append(app.el('div', 'wall'), app.el('div', 'scrim'), st, cz, fr);
      ph.append(scr);
      root.append(ph);

      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          lyric.textContent = s.line;
          bt.textContent = tPos.textContent = app.fmt(s.pos);
          tDur.textContent = app.fmt(s.dur);
          sd.textContent = `/ ${app.fmt(s.dur)}`;
          ph.style.setProperty('--p', clamp(s.pos / (s.dur || 1), 0, 1).toFixed(4));
          ph.style.setProperty('--v', s.volume.toFixed(4));
        },
        frame(a) {
          if (!reduced.matches && app.s.playing) {
            bt.style.transform = `scale(${(1 + a.pulse * 0.025).toFixed(3)})`;
          } else {
            bt.style.transform = '';
          }
        },
      };
    },
  });

  // 10. Телевізор з кліпом — bulging retro walnut TV on splayed legs with rabbit-ear antenna, scanline CRT chyron & side knobs
  add({
    name: 'Телевізор з кліпом', from: ['MTV', 'https://en.wikipedia.org/wiki/MTV'],
    from: ['MTV', 'https://en.wikipedia.org/wiki/MTV'],
    css: `
      .tv{position:relative;width:380px;height:336px}
      .ant{position:absolute;left:76px;top:0;width:154px;height:42px;pointer-events:none;z-index:1}
      .legs{position:absolute;left:36px;right:36px;bottom:0;height:32px;pointer-events:none;z-index:1}
      .cab{position:absolute;left:4px;right:4px;top:36px;height:272px;border-radius:20px;background:var(--tx-wood),linear-gradient(160deg,#704123,#432310 68%,#2d1609);box-shadow:0 18px 34px rgba(0,0,0,.5),inset 1.5px 1.5px 0 rgba(255,214,172,.38),inset 0 -5px 0 #1f0e05;padding:13px;display:grid;grid-template-columns:1fr 94px;gap:11px;z-index:2}
      /* Bulging CRT bezel & scanline glass screen */
      .bezel{position:relative;border-radius:24px;padding:9px;background:linear-gradient(145deg,#2a2930,#121216);box-shadow:inset 0 2px 8px #000,0 1px 0 rgba(255,215,175,.22);display:flex;flex-direction:column;justify-content:space-between}
      .crt{position:relative;flex:1;border-radius:26px / 22px;overflow:hidden;background:#0a0b0f;box-shadow:inset 0 0 22px rgba(0,0,0,.85),0 0 0 2px #08080b}
      .crt-art{position:absolute;inset:-4px;background:var(--art) center/cover no-repeat;transition:transform .2s}
      .scan{position:absolute;inset:0;pointer-events:none;background:var(--tx-dust),repeating-linear-gradient(180deg,rgba(0,0,0,.28) 0 2px,transparent 2px 4px),radial-gradient(circle at 26% 20%,rgba(255,255,255,.22),transparent 36%)}
      /* Lower-left music-video chyron strap */
      .chyron{position:absolute;left:10px;right:16px;bottom:10px;z-index:3;padding:6px 10px 7px;border-radius:4px;background:rgba(12,13,18,.86);border-left:4px solid var(--accent);box-shadow:0 4px 12px rgba(0,0,0,.6)}
      .plat{font:750 10.5px/1 var(--f-cond);color:var(--accent);letter-spacing:.03em}
      .title{font:700 14px/1.16 var(--f-cond);color:#fff;margin-top:2px}
      .artist{font:400 11.5px/1.18 "Segoe UI",sans-serif;color:#cfd3e2}
      .lyric{font:italic 11px/1.2 var(--f-book);color:#ffe9a8;margin-top:2px}
      /* OSD phosphor seek bar under the CRT */
      .osd{margin-top:6px;display:flex;align-items:center;gap:6px;padding:0 4px}
      .tm{font:600 10.5px/1 var(--f-mono);color:#9ef5b8}
      .s-bar{position:relative;flex:1;height:14px;display:flex;align-items:center}
      .s-rail{width:100%;height:4px;border-radius:2px;background:#06070a;box-shadow:inset 0 1px 2px #000;overflow:hidden}
      .s-fill{height:100%;width:calc(var(--p,0)*100%);background:linear-gradient(90deg,#5df28d,var(--accent))}
      .s-blk{position:absolute;left:calc(var(--p,0)*100%);width:8px;height:10px;margin-left:-4px;border-radius:1.5px;background:#eafff0;box-shadow:0 0 6px #5df28d}
      /* Right champagne-metal side panel with rotary knobs & speaker cloth */
      .panel{border-radius:12px;background:var(--tx-metal),linear-gradient(180deg,#d8d0c0,#a89f8e);color:#1f1c18;padding:7px 8px 8px;box-shadow:inset 0 1px 0 #fff,0 2px 6px rgba(0,0,0,.45);display:flex;flex-direction:column;justify-content:space-between;align-items:center}
      .p-win{width:100%;display:flex;justify-content:space-between}
      .p-win .b{width:26px;height:26px;border-radius:6px;background:rgba(30,26,20,.14);color:#24201b}
      .p-win .b:hover{background:rgba(30,26,20,.26)}
      .p-win .b svg{width:13px;height:13px}
      .ch-grid{display:grid;grid-template-columns:1fr 1fr;gap:4px;width:100%}
      .ch-grid .b{height:27px;border-radius:6px;background:linear-gradient(180deg,#343238,#1c1b1f);color:#f3efe6;box-shadow:0 2px 0 #0d0c0f}
      .ch-grid .b:hover{background:#434048}
      .ch-grid .b.play{grid-column:1/-1;height:31px;background:var(--accent);color:#121216;box-shadow:0 2px 0 rgba(0,0,0,.55),inset 0 1px 0 rgba(255,255,255,.5)}
      .liked .ch-grid .like svg{fill:var(--accent);stroke:var(--accent)}
      /* Rotary volume dial */
      .dial-box{position:relative;width:54px;height:54px;display:grid;place-items:center}
      .dial-box::after{content:"";position:absolute;inset:-2px;border-radius:50%;background:conic-gradient(from 225deg,#1f1c18 calc(var(--v,.6)*270deg),rgba(31,28,24,.22) 0 270deg,transparent 0);-webkit-mask:radial-gradient(circle,transparent 22px,#000 23px);mask:radial-gradient(circle,transparent 22px,#000 23px);pointer-events:none}
      .knob{width:42px;height:42px;border-radius:50%;background:radial-gradient(circle at 35% 28%,#4b4852,#1c1b20 70%);box-shadow:0 3px 6px rgba(0,0,0,.45),inset 0 1px 0 rgba(255,255,255,.3);position:relative}
      .knob::before{content:"";position:absolute;left:50%;top:4px;width:3px;height:14px;margin-left:-1.5px;border-radius:1.5px;background:#f7e8c8;transform-origin:50% 17px;transform:rotate(calc(var(--v,.6)*270deg - 135deg))}
      .grille{width:100%;height:30px;border-radius:6px;background:var(--tx-cloth),#2b231b;box-shadow:inset 0 2px 5px rgba(0,0,0,.75)}
    `,
    mount(root, app) {
      const tv = app.el('div', 'tv');
      const ant = svg('svg', { class: 'ant', viewBox: '0 0 154 42' });
      const rodL = svg('line', { x1: '77', y1: '40', x2: '16', y2: '5', stroke: '#bfc4d0', 'stroke-width': '2.4', 'stroke-linecap': 'round' }, ant);
      const rodR = svg('line', { x1: '77', y1: '40', x2: '138', y2: '5', stroke: '#bfc4d0', 'stroke-width': '2.4', 'stroke-linecap': 'round' }, ant);
      svg('circle', { cx: '16', cy: '5', r: '3.2', fill: '#e6e9f2' }, ant);
      svg('circle', { cx: '138', cy: '5', r: '3.2', fill: '#e6e9f2' }, ant);
      svg('path', { d: 'M62 42 A15 11 0 0 1 92 42 Z', fill: '#2a282e' }, ant);

      const legs = svg('svg', { class: 'legs', viewBox: '0 0 308 32' });
      svg('polygon', { points: '34,0 48,0 26,26 16,26', fill: '#4e2912' }, legs);
      svg('polygon', { points: '22,20 31,20 26,29 16,29', fill: '#d9b56e' }, legs);
      svg('polygon', { points: '274,0 260,0 282,26 292,26', fill: '#4e2912' }, legs);
      svg('polygon', { points: '286,20 277,20 282,29 292,29', fill: '#d9b56e' }, legs);

      const cab = app.el('div', 'cab'), bez = app.el('div', 'bezel'), crt = app.el('div', 'crt');
      const ca = app.el('div', 'crt-art'), chy = app.el('div', 'chyron');
      const title = app.el('div', 'title one'), artist = app.el('div', 'artist one'), lyric = app.el('div', 'lyric one');
      chy.append(app.el('div', 'plat', 'Spotify'), title, artist, lyric);
      crt.append(ca, app.el('div', 'scan'), chy);

      const osd = app.el('div', 'osd'), tPos = app.el('span', 'tm num'), tDur = app.el('span', 'tm num');
      const sb = app.drag(app.el('div', 's-bar'));
      const sr = app.el('div', 's-rail'); sr.append(app.el('div', 's-fill'));
      sb.append(sr, app.el('div', 's-blk'));
      osd.append(tPos, sb, tDur);
      bez.append(crt, osd);

      const pan = app.el('div', 'panel'), pw = app.el('div', 'p-win');
      pw.append(app.btn('stage'), app.btn('close'));
      const cg = app.el('div', 'ch-grid');
      cg.append(app.btn('play'), app.btn('prev'), app.btn('next'), app.btn('like'));
      const db = app.el('div', 'dial-box'), kn = app.vol(app.el('div', 'knob'), knobFrom);
      db.append(kn);
      const gr = app.el('div', 'grille');
      pan.append(pw, cg, db, gr);

      cab.append(bez, pan);
      tv.append(ant, legs, cab);
      root.append(tv);

      return {
        state(s, t) {
          title.textContent = t.title;
          artist.textContent = t.artist;
          lyric.textContent = s.line;
          tPos.textContent = app.fmt(s.pos);
          tDur.textContent = app.fmt(s.dur);
          tv.style.setProperty('--p', clamp(s.pos / (s.dur || 1), 0, 1).toFixed(4));
          tv.style.setProperty('--v', s.volume.toFixed(4));
        },
        frame(a, time) {
          if (!app.s.playing || reduced.matches) {
            ca.style.transform = '';
            return;
          }
          const z = 1.02 + a.bass * 0.05, jx = a.beat ? (Math.sin(time * 43) * 2.2) : 0;
          ca.style.transform = `scale(${z.toFixed(3)}) translateX(${jx.toFixed(1)}px)`;
          rodL.setAttribute('x2', (16 - a.pulse * 2.5).toFixed(1));
          rodR.setAttribute('x2', (138 + a.pulse * 2.5).toFixed(1));
        },
      };
    },
  });
})();
