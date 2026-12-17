'use strict';
// Version 5: the picked looks in Cueflow's own style (see CONTRACT.md, "Version 5"). Same order as looks/v5-order.txt.
(() => {
  const text = (n, v) => { if (n.textContent !== v) n.textContent = v; };

  // 1. The belt player's layout without the player: a wide window with the cover, big buttons in one row, volume below.
  Looks.add('claude', 'mini', {
    name: 'Віконце',
    was: 'claude-mini-2',
    css: CF.css + `
.card{position:relative;width:300px;padding:12px 14px 14px;border-radius:18px;display:grid;gap:10px}
.top{display:flex;align-items:center;gap:2px;height:26px}.top .cf-src{flex:1;padding-left:4px}.top .cf-btn{width:26px;height:26px}
.win{height:118px;border-radius:12px;background:#26262e var(--art) center 40%/cover;box-shadow:inset 0 0 0 1px rgba(255,255,255,.14)}
.names{min-width:0}.names .cf-t2{margin-top:2px}
.seek{display:grid;grid-template-columns:30px 1fr 30px;align-items:center;gap:6px}.seek .cf-time:last-child{text-align:right}
.ctl{display:flex;align-items:center;justify-content:center;gap:10px}
.vol{display:flex;align-items:center;gap:8px;color:var(--muted)}.vol .cf-rail{flex:1}.vol svg.i{flex:none}`,
    mount(root, app) {
      const card = app.el('div', 'card cf-solid');
      card.innerHTML = `<div class="top"><span class="cf-src">Spotify</span></div><div class="win"></div>
<div class="names"><div class="one cf-big"></div><div class="one cf-t2"></div></div>
<div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div>
<div class="ctl"></div><div class="vol"><div class="cf-rail vol"></div></div>`;
      const $ = (q) => card.querySelector(q);
      $('.top').append(app.btn('stage', 'cf-btn'), app.btn('close', 'cf-btn'));
      $('.ctl').append(app.btn('like', 'cf-btn'), app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'));
      $('.vol').prepend(app.icon('volume'));
      const rail = app.drag($('.seek .cf-rail')), vol = app.vol($('.vol .cf-rail'));
      const [title, artist] = [$('.cf-big'), $('.names .cf-t2')], [pos, dur] = card.querySelectorAll('.seek .cf-time');
      root.append(card);
      let p = '', v = '';
      return {
        state(s, t) {
          text(title, t.title); text(artist, t.artist); text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = (s.dur ? clamp(s.pos / s.dur, 0, 1) : 0).toFixed(3), w = clamp(s.volume, 0, 1).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
          if (w !== v) { v = w; vol.style.setProperty('--p', w); }
        },
      };
    },
  });

  // 2. Vertical side strip with rotated title/artist and a quiet wing that slides out while playing.
  Looks.add('claude', 'mini', {
    name: 'Альбом зі стрічкою',
    was: 'claude-mini-5',
    css: CF.css + `
.wrap{position:relative;width:376px;height:300px}
.wing{position:absolute;right:0;top:16px;bottom:16px;width:72px;border-radius:0 18px 18px 0;padding:16px 14px 16px 24px;
  display:flex;flex-direction:column;align-items:center;justify-content:center;gap:12px;
  background:radial-gradient(120% 80% at 100% 50%,color-mix(in srgb,var(--accent) 18%,transparent),transparent 72%),rgb(23 22 27/.96);
  transition:transform .38s var(--out)}
.wing .eq{display:flex;align-items:flex-end;gap:3px;height:36px}
.wing .eq i{width:3px;height:36px;border-radius:2px;background:var(--accent);transform-origin:50% 100%;transform:scaleY(.2);opacity:.85}
.wing .bar{width:3px;flex:1;max-height:76px;border-radius:2px;background:rgba(255,255,255,.12);position:relative;overflow:hidden}
.wing .bar i{position:absolute;left:0;right:0;bottom:0;height:100%;background:var(--accent);transform-origin:50% 100%;transform:scaleY(var(--p,0))}
.card{position:relative;z-index:2;width:320px;height:300px;border-radius:18px;overflow:hidden;display:grid;grid-template-columns:110px 1fr}
.obi{position:relative;height:300px;display:flex;padding:10px 0 10px 4px;border-right:1px solid rgba(255,255,255,.08);
  background:linear-gradient(180deg,color-mix(in srgb,var(--accent) 10%,transparent),transparent 42%)}
.obi::before{content:"";position:absolute;left:0;top:14px;bottom:14px;width:3px;border-radius:0 2px 2px 0;background:var(--accent)}
.col{width:46px;height:100%;display:flex;flex-direction:column;align-items:center;gap:4px;border-right:1px solid rgba(255,255,255,.07)}
.col .sm{width:26px;height:26px}.col .gap{flex:1}
.ver{flex:1;min-width:0;height:100%;writing-mode:vertical-rl;transform:rotate(180deg);padding:6px 8px 6px 6px;
  display:flex;flex-direction:column;justify-content:center;gap:3px;overflow:hidden}
.ver .cf-big,.ver .cf-t2{display:block;max-height:268px;white-space:nowrap;overflow:hidden;text-overflow:ellipsis;flex-shrink:0}
.main{display:flex;flex-direction:column;padding:10px 12px 12px;gap:8px;min-width:0}
.art-box{position:relative;flex:1;min-height:0;border-radius:12px}
.art-box .badge{position:absolute;right:8px;top:8px;height:22px;padding:0 7px;border-radius:11px;background:rgb(23 22 27/.84);
  box-shadow:inset 0 0 0 1px var(--edge);display:flex;align-items:center;gap:2.5px}
.art-box .badge i{width:2.5px;height:11px;border-radius:1.5px;background:var(--accent);transform-origin:50% 100%;transform:scaleY(.25)}
.seek{display:grid;grid-template-columns:28px 1fr 28px;align-items:center;gap:6px}.seek .cf-time:last-child{text-align:right}
.foot{display:flex;align-items:center;gap:7px;color:var(--muted)}.foot .cf-src{margin-right:auto}.foot svg.i{flex:none;width:14px;height:14px}.foot .cf-rail{width:76px}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="wing cf-solid"><div class="bar"><i></i></div><div class="eq"><i></i><i></i><i></i><i></i></div></div>
<div class="card cf-solid"><div class="obi"><div class="col"><i class="gap"></i></div><div class="ver"><div class="cf-big"></div><div class="cf-t2"></div></div></div>
<div class="main"><div class="art-box cf-art"><span class="badge"><i></i><i></i><i></i><i></i></span></div>
<div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div>
<div class="foot"><span class="cf-src">Spotify</span><div class="cf-rail vol"></div></div></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      const col = $('.col'), gap = $('.col .gap');
      col.insertBefore(app.btn('close', 'cf-btn sm'), gap);
      col.insertBefore(app.btn('stage', 'cf-btn sm'), gap);
      col.append(app.btn('like', 'cf-btn'), app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'));
      $('.foot').insertBefore(app.icon('volume'), $('.foot .cf-rail'));
      const rail = app.drag($('.seek .cf-rail')), vol = app.vol($('.foot .cf-rail'));
      const title = $('.ver .cf-big'), artist = $('.ver .cf-t2');
      const [pos, dur] = wrap.querySelectorAll('.seek .cf-time');
      const wing = $('.wing'), wingBar = $('.wing .bar i');
      const wEq = [...wrap.querySelectorAll('.wing .eq i')], bEq = [...wrap.querySelectorAll('.badge i')];
      root.append(wrap);
      let p = '', v = '', out = 1;
      return {
        state(s, t) {
          text(title, t.title); text(artist, t.artist); text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = (s.dur ? clamp(s.pos / s.dur, 0, 1) : 0).toFixed(3), w = clamp(s.volume, 0, 1).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); wingBar.style.setProperty('--p', k); }
          if (w !== v) { v = w; vol.style.setProperty('--p', w); }
        },
        frame(a, time, dt) {
          const play = app.s.playing, still = reduced.matches;
          out += ((play ? 1 : 0) - out) * Math.min(1, dt * 6);
          const x = -46 * (1 - out) + (play && !still ? a.bass * 3.5 : 0);
          wing.style.transform = `translateX(${x.toFixed(1)}px)`;
          const vals = [a.bass, a.bands[7], a.bands[13], a.high * 1.4];
          for (let i = 0; i < 4; i++) {
            const sc = (play && !still ? .2 + .8 * clamp(vals[i], 0, 1) : .2).toFixed(2);
            wEq[i].style.transform = `scaleY(${sc})`;
            bEq[i].style.transform = `scaleY(${sc})`;
          }
        },
      };
    },
  });

  // 3. Step grid seek (2x8 tiles) with a rotary volume ring and compact audio level bars.
  Looks.add('claude', 'mini', {
    name: 'Сітка кроків',
    was: 'claude-mini-9',
    css: CF.css + `
.card{width:396px;padding:14px 16px 12px;border-radius:18px;display:grid;gap:12px}
.top{display:grid;grid-template-columns:76px 1fr 56px;gap:12px;align-items:center}
.pic{width:76px;height:76px;border-radius:12px}
.meta{min-width:0;display:grid;gap:2px}
.meta .cf-line{margin-top:2px;color:#d6d6df}
.trow{display:flex;align-items:center;gap:8px;margin-top:4px}
.lv{flex:1;height:12px;display:flex;align-items:flex-end;gap:2px}
.lv i{flex:1;height:12px;border-radius:1.5px;background:rgba(255,255,255,.32);transform-origin:50% 100%;transform:scaleY(.2)}
.dial{position:relative;width:54px;height:54px;border-radius:50%;display:grid;place-items:center;color:var(--muted);--v:.6}
.dial::before{content:"";position:absolute;inset:0;border-radius:50%;
  background:conic-gradient(from 225deg,#dcdce4 calc(var(--v)*270deg),rgba(255,255,255,.16) 0 270deg,transparent 0);
  -webkit-mask:radial-gradient(circle closest-side,transparent calc(100% - 3.5px),#000 calc(100% - 2.5px));
  mask:radial-gradient(circle closest-side,transparent calc(100% - 3.5px),#000 calc(100% - 2.5px))}
.dial .dot{position:absolute;inset:0;transform:rotate(calc(var(--v)*270deg - 135deg));pointer-events:none}
.dial .dot::after{content:"";position:absolute;left:50%;top:-1px;width:6px;height:6px;margin-left:-3px;border-radius:50%;background:#fff;
  box-shadow:0 1px 4px rgba(0,0,0,.5);transition:scale .12s}
.dial:is(:hover,:focus-visible) .dot::after{scale:1.3}
.dial svg.i{width:14px;height:14px}
.pads{display:grid;grid-template-columns:repeat(8,1fr);gap:6px;padding:2px 0;border-radius:10px}
.pads i{position:relative;height:36px;border-radius:8px;background:rgba(255,255,255,.055);
  box-shadow:inset 0 0 0 1px rgba(255,255,255,.08);overflow:hidden;pointer-events:none;transition:transform .12s var(--out)}
.pads i::before{content:"";position:absolute;inset:0;background:var(--accent);opacity:var(--o,0)}
.pads i::after{content:"";position:absolute;left:8px;right:8px;top:4px;height:2.5px;border-radius:2px;background:var(--accent);opacity:var(--t,.12)}
.bot{display:flex;align-items:center;gap:6px}
.bot .cf-src{margin-left:auto;margin-right:4px}.bot .sm{width:26px;height:26px}`,
    mount(root, app) {
      const card = app.el('div', 'card cf-solid');
      card.innerHTML = `<div class="top"><div class="pic cf-art"></div>
<div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div>
<div class="trow"><span class="cf-time"></span><span class="lv">${'<i></i>'.repeat(10)}</span><span class="cf-time"></span></div></div>
<div class="dial"><i class="dot"></i></div></div>
<div class="pads">${'<i></i>'.repeat(16)}</div>
<div class="bot"><span class="cf-src">Spotify</span></div>`;
      const $ = (q) => card.querySelector(q);
      const dial = $('.dial');
      dial.append(app.icon('volume'));
      app.vol(dial, (e, r) => {
        const deg = Math.atan2(e.clientX - r.left - r.width / 2, -(e.clientY - r.top - r.height / 2)) * 180 / Math.PI;
        return (clamp(deg, -135, 135) + 135) / 270;
      });
      const pads = $('.pads'), tiles = [...card.querySelectorAll('.pads i')], lv = [...card.querySelectorAll('.lv i')];
      app.drag(pads, { from: (e, r) => ((e.clientY - r.top > r.height / 2 ? 8 : 0) + clamp((e.clientX - r.left) / r.width, 0, .999) * 8) / 16 });
      const bot = $('.bot'), src = $('.bot .cf-src');
      for (const b of [app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn')]) bot.insertBefore(b, src);
      bot.append(app.btn('stage', 'cf-btn sm'), app.btn('close', 'cf-btn sm'));
      const title = $('.cf-big'), artist = $('.cf-t2'), line = $('.cf-line');
      const [pos, dur] = card.querySelectorAll('.trow .cf-time');
      root.append(card);
      let v = '', on = 0, prevIdx = -1;
      return {
        state(s, t) {
          text(title, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const w = clamp(s.volume, 0, 1).toFixed(3);
          if (w !== v) { v = w; dial.style.setProperty('--v', w); }
          on = s.dur ? clamp(s.pos / s.dur, 0, 1) * 16 : 0;
          const idx = Math.min(15, Math.floor(on));
          if (idx !== prevIdx) {
            prevIdx = idx;
            for (let i = 0; i < 16; i++) {
              tiles[i].style.setProperty('--o', i < idx ? '.24' : i === idx ? '.65' : '0');
              tiles[i].style.setProperty('--t', i <= idx ? '1' : '.1');
              if (i !== idx) tiles[i].style.transform = '';
            }
          }
        },
        frame(a) {
          const play = app.s.playing, still = reduced.matches;
          const idx = Math.min(15, Math.floor(on));
          if (tiles[idx]) {
            tiles[idx].style.setProperty('--o', (play ? .48 + a.pulse * .44 : .45).toFixed(2));
            tiles[idx].style.transform = play && !still ? `scale(${(1 + a.pulse * .06).toFixed(3)})` : '';
          }
          for (let i = 0; i < 10; i++) {
            const sc = play && !still ? .16 + .84 * clamp(a.bands[i * 3] * 1.15, 0, 1) : .16;
            lv[i].style.transform = `scaleY(${sc.toFixed(2)})`;
          }
        },
      };
    },
  });

  // 4. Frameless desktop layout: bare cover and detached floating Cueflow pills, no enclosing window.
  Looks.add('claude', 'mini', {
    name: 'Без вікна',
    was: 'claude-s2-mini-6',
    css: CF.css + `
.free{position:relative;width:396px;height:292px}
.pic{position:absolute;left:4px;top:6px;width:162px;height:162px;border-radius:16px}
.util{position:absolute;right:0;top:6px;height:30px;padding:0 4px 0 11px;border-radius:15px;display:flex;align-items:center;gap:2px}
.util .cf-btn{width:24px;height:24px}.util .cf-src{margin-right:4px}
.tx{position:absolute;left:180px;right:0;top:48px;height:120px;display:flex;flex-direction:column;justify-content:center;gap:4px;
  padding:12px 14px;border-radius:16px}
.tx .cf-big{font-size:21px;line-height:1.15;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden;overflow-wrap:anywhere}
.tx .cf-t2{font-size:12.5px}.tx .cf-line{margin-top:2px;color:#d6d6df}
.dock{position:absolute;left:0;right:0;top:180px;height:48px;padding:0 12px;border-radius:24px;display:flex;align-items:center;gap:6px}
.dock .vol{margin-left:auto;display:flex;align-items:center;gap:7px;color:var(--muted);width:128px}.dock .vol .cf-rail{flex:1}.dock .vol svg.i{flex:none;width:15px;height:15px}
.wave-bar{position:absolute;left:0;right:0;bottom:6px;height:46px;padding:6px 12px;border-radius:16px;
  display:grid;grid-template-columns:30px 1fr 30px;align-items:center;gap:8px}
.wave-bar .cf-time:last-child{text-align:right}
.wf{height:28px;display:flex;align-items:center;gap:2px;border-radius:6px}
.wf i{flex:1;height:26px;border-radius:1.5px;background:rgba(255,255,255,.24);transform-origin:50% 50%;pointer-events:none;transition:background-color .14s}
.wf i.on{background:var(--accent)}`,
    mount(root, app) {
      const free = app.el('div', 'free');
      free.innerHTML = `<div class="pic cf-cover"></div>
<div class="util cf-solid"><span class="cf-src">Spotify</span></div>
<div class="tx cf-solid"><div class="cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div>
<div class="dock cf-solid"><div class="vol"><div class="cf-rail vol"></div></div></div>
<div class="wave-bar cf-solid"><span class="cf-time"></span><div class="wf">${'<i></i>'.repeat(48)}</div><span class="cf-time"></span></div>`;
      const $ = (q) => free.querySelector(q);
      $('.util').append(app.btn('stage', 'cf-btn'), app.btn('close', 'cf-btn'));
      const dock = $('.dock'), vBox = $('.dock .vol');
      for (const b of [app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn')]) dock.insertBefore(b, vBox);
      vBox.prepend(app.icon('volume'));
      const vol = app.vol($('.dock .cf-rail')), wf = app.drag($('.wf'));
      const bars = [...wf.querySelectorAll('i')], pic = $('.pic');
      const baseH = bars.map((_, i) => .22 + .78 * Math.abs(Math.sin(i * .47 + .6) * Math.cos(i * .19 - .3)));
      const title = $('.tx .cf-big'), artist = $('.tx .cf-t2'), line = $('.tx .cf-line');
      const [pos, dur] = free.querySelectorAll('.wave-bar .cf-time');
      root.append(free);
      let v = '', lit = -1;
      return {
        state(s, t) {
          text(title, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const w = clamp(s.volume, 0, 1).toFixed(3);
          if (w !== v) { v = w; vol.style.setProperty('--p', w); }
          const n = Math.round((s.dur ? clamp(s.pos / s.dur, 0, 1) : 0) * bars.length);
          if (n !== lit) {
            lit = n;
            for (let i = 0; i < bars.length; i++) bars[i].classList.toggle('on', i < n);
          }
        },
        frame(a) {
          const play = app.s.playing, still = reduced.matches;
          for (let i = 0; i < bars.length; i++) {
            const b = play && !still ? a.bands[(i * 7) % 32] : .25;
            const sc = clamp(baseH[i] * (.45 + b * .85), .14, 1);
            bars[i].style.transform = `scaleY(${sc.toFixed(2)})`;
          }
          if (!still) {
            pic.style.transform = play
              ? `perspective(700px) rotateY(${(5 - a.bass * 5).toFixed(1)}deg) scale(${(1 + a.pulse * .018).toFixed(3)})`
              : 'perspective(700px) rotateY(4deg)';
          }
        },
      };
    },
  });

  // 5. A living waveform line across the card: flat ahead, trembling with sound behind and at the playhead.
  Looks.add('claude', 'mini', {
    name: 'Тремтливий дріт',
    was: 'claude-s3-mini-4',
    css: CF.css + `
.card{width:384px;padding:12px 16px 14px;border-radius:18px;display:grid;gap:10px}
.top{display:flex;align-items:center;gap:2px;height:24px}.top .cf-src{flex:1}.top .cf-btn{width:26px;height:26px}
.hero{display:grid;grid-template-columns:88px 1fr;gap:14px;align-items:center}
.pic{width:88px;height:88px;border-radius:12px}
.meta{min-width:0;display:grid;gap:3px}.meta .cf-line{margin-top:3px;color:#d6d6df}
.wire-box{display:grid;gap:2px}
.times{display:flex;justify-content:space-between}
.wire{position:relative;height:56px;border-radius:10px;background:rgba(255,255,255,.03);box-shadow:inset 0 0 0 1px rgba(255,255,255,.07);overflow:hidden}
.wire canvas{display:block;width:100%;height:100%;pointer-events:none}
.bot{display:flex;align-items:center;gap:6px}
.bot .vol{margin-left:auto;display:flex;align-items:center;gap:7px;color:var(--muted);width:118px}.bot .vol .cf-rail{flex:1}.bot .vol svg.i{flex:none;width:15px;height:15px}`,
    mount(root, app) {
      const card = app.el('div', 'card cf-solid');
      card.innerHTML = `<div class="top"><span class="cf-src">Spotify</span></div>
<div class="hero"><div class="pic cf-art"></div><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div></div>
<div class="wire-box"><div class="times"><span class="cf-time"></span><span class="cf-time"></span></div><div class="wire"><canvas width="704" height="112"></canvas></div></div>
<div class="bot"><div class="vol"><div class="cf-rail vol"></div></div></div>`;
      const $ = (q) => card.querySelector(q);
      $('.top').append(app.btn('stage', 'cf-btn'), app.btn('close', 'cf-btn'));
      const bot = $('.bot'), vBox = $('.bot .vol');
      for (const b of [app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn')]) bot.insertBefore(b, vBox);
      vBox.prepend(app.icon('volume'));
      const wire = app.drag($('.wire')), vol = app.vol($('.bot .cf-rail'));
      const cv = $('.wire canvas'), g = cv.getContext('2d');
      g.scale(2, 2);
      const title = $('.meta .cf-big'), artist = $('.meta .cf-t2'), line = $('.meta .cf-line');
      const [pos, dur] = card.querySelectorAll('.times .cf-time');
      root.append(card);
      let v = '', pNum = 0, accent = '#cfd2dc', hov = false;
      wire.addEventListener('pointerenter', () => { hov = true; });
      wire.addEventListener('pointerleave', () => { hov = false; });
      const drawWire = (a, t) => {
        const W = 352, H = 56, Y = 28, pad = 10, span = W - pad * 2, hx = pad + pNum * span;
        const play = app.s.playing, still = reduced.matches;
        const amp = play && !still ? 1 : .2;
        g.clearRect(0, 0, W, H);
        // Unplayed quiet straight rail ahead of the playhead
        g.strokeStyle = 'rgba(255,255,255,.2)';
        g.lineWidth = 2;
        g.lineCap = 'round';
        g.beginPath();
        g.moveTo(hx, Y);
        g.lineTo(W - pad, Y);
        g.stroke();
        // Played living waveform wire up to the playhead
        g.strokeStyle = accent;
        g.lineWidth = 2;
        g.lineJoin = 'round';
        g.beginPath();
        for (let x = pad; x <= hx; x += 2.5) {
          const q = (x - pad) / span;
          const near = Math.exp(-Math.pow((x - hx) / 26, 2));
          const env = Math.sin(q * Math.PI * 11) * .55 + Math.cos(q * Math.PI * 23) * .45;
          const vib = (still ? 0 : Math.sin(x * .22 - t * 11) * a.mid * 9) + (env * 7 + near * (a.bass * 15 + a.high * 5));
          const fade = Math.min(1, (x - pad) / 14);
          const y = Y + clamp(vib * amp * fade, -22, 22);
          if (x === pad) g.moveTo(x, y); else g.lineTo(x, y);
        }
        g.lineTo(hx, Y);
        g.stroke();
        // Crisp playhead dot
        g.fillStyle = '#fff';
        g.beginPath();
        g.arc(hx, Y, (hov ? 5 : 4) + (play && !still ? a.pulse * 1.4 : 0), 0, Math.PI * 2);
        g.fill();
      };
      return {
        state(s, t) {
          text(title, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          pNum = s.dur ? clamp(s.pos / s.dur, 0, 1) : 0;
          accent = t.accent || '#cfd2dc';
          const w = clamp(s.volume, 0, 1).toFixed(3);
          if (w !== v) { v = w; vol.style.setProperty('--p', w); }
          drawWire(app.a, 0);
        },
        frame(a, t) { drawWire(a, t); },
      };
    },
  });

  // 6. Calm split card folded in two: cover + controls on the left half, metadata + two-line lyrics + seek on the right.
  Looks.add('claude', 'mini', {
    name: 'Подвійна картка',
    was: 'claude-s3-mini-10',
    css: CF.css + `
.card{width:396px;height:248px;border-radius:18px;overflow:hidden;display:grid;grid-template-columns:178px 1fr}
.lf{padding:14px 14px 12px;display:flex;flex-direction:column;align-items:center;justify-content:space-between;
  border-right:1px solid rgba(255,255,255,.08);
  background:radial-gradient(120% 80% at 50% 18%,color-mix(in srgb,var(--accent) 16%,transparent),transparent 72%),rgba(0,0,0,.2)}
.lf .pic{width:148px;height:148px;border-radius:13px}
.ctl{display:flex;align-items:center;justify-content:center;gap:6px;width:100%}
.rt{padding:10px 14px 12px 16px;display:flex;flex-direction:column;min-width:0}
.top{display:flex;align-items:center;gap:2px;height:24px}.top .cf-src{flex:1}.top .cf-btn{width:26px;height:26px}
.meta{margin-top:8px;min-width:0}.meta .cf-t2{margin-top:2px}
.lyrics{margin:auto 0;padding:8px 0;display:grid;gap:3px;min-width:0}
.lyrics .now{color:#f7f7fa;font-weight:500}.lyrics .nx{color:var(--muted);opacity:.62}
.seek-wrap{margin-top:2px}
.ft{display:flex;align-items:center;gap:8px;margin-top:4px;color:var(--muted)}
.ft .times{white-space:nowrap}.ft .vol{margin-left:auto;display:flex;align-items:center;gap:6px;width:90px}
.ft .vol .cf-rail{flex:1}.ft .vol svg.i{flex:none;width:14px;height:14px}`,
    mount(root, app) {
      const card = app.el('div', 'card cf-solid');
      card.innerHTML = `<div class="lf"><div class="pic cf-cover"></div><div class="ctl"></div></div>
<div class="rt"><div class="top"><span class="cf-src">Spotify</span></div>
<div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div>
<div class="lyrics"><div class="one cf-line now"></div><div class="one cf-t2 nx"></div></div>
<div class="seek-wrap"><div class="cf-rail"></div></div>
<div class="ft"><span class="cf-time times"></span><div class="vol"><div class="cf-rail vol"></div></div></div></div>`;
      const $ = (q) => card.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      $('.top').append(app.btn('stage', 'cf-btn'), app.btn('close', 'cf-btn'));
      $('.ft .vol').prepend(app.icon('volume'));
      const rail = app.drag($('.seek-wrap .cf-rail')), vol = app.vol($('.ft .cf-rail'));
      const title = $('.meta .cf-big'), artist = $('.meta .cf-t2');
      const now = $('.lyrics .now'), nx = $('.lyrics .nx'), times = $('.ft .times'), pic = $('.lf .pic');
      root.append(card);
      let p = '', v = '', lastLine = '';
      return {
        state(s, t) {
          text(title, t.title); text(artist, t.artist);
          text(times, `${app.fmt(s.pos)} / ${app.fmt(s.dur)}`);
          const cur = s.line || '', nxt = s.nextLine || '';
          if (cur !== lastLine) {
            if (lastLine && cur && !reduced.matches) {
              now.animate([{ transform: 'translateY(12px)', opacity: .25 }, { transform: 'none', opacity: 1 }], { duration: 280, easing: 'cubic-bezier(.22,.8,.24,1)' });
            }
            lastLine = cur;
            text(now, cur);
          }
          text(nx, nxt);
          const k = (s.dur ? clamp(s.pos / s.dur, 0, 1) : 0).toFixed(3), w = clamp(s.volume, 0, 1).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
          if (w !== v) { v = w; vol.style.setProperty('--p', w); }
        },
        frame(a) {
          if (reduced.matches) return;
          pic.style.transform = app.s.playing ? `scale(${(1 + a.bass * .022).toFixed(3)})` : 'none';
        },
      };
    },
  });
})();
