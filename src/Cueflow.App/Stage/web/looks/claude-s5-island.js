'use strict';
// Version 5: the picked looks in Cueflow's own style (see CONTRACT.md, "Version 5"). Same order as looks/v5-order.txt.
(() => {
  // Writes only what changed: an island is on the screen all day, and a write that changes nothing still repaints.
  const text = (n, v) => { if (n.textContent !== v) n.textContent = v; };
  const prog = (s) => (s.dur ? clamp(s.pos / s.dur, 0, 1) : 0);
  const circle = (e, r) => ((Math.atan2(e.clientX - r.left - r.width / 2, -(e.clientY - r.top - r.height / 2)) / (Math.PI * 2)) + 1) % 1;
  const WAVE = Array.from({ length: 48 }, (_, i) => .26 + .74 * Math.abs(Math.sin(i * .41 + .5) * Math.cos(i * .17 - .3) * .78 + Math.sin(i * 1.13) * .22));

  // 1. The round cover turns while the music plays; open, a ring round it is the time (the old tonearm).
  Looks.add('claude', 'island', {
    name: 'Вертушка',
    was: 'claude-island-2',
    css: CF.css + `
.pill{position:relative;width:236px;height:40px;border-radius:20px;overflow:hidden;transition:width .32s var(--out),height .32s var(--out),border-radius .32s var(--out)}
.open .pill{width:440px;height:150px;border-radius:26px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.small{display:flex;align-items:center;gap:10px;padding:0 14px 0 5px}
.big{opacity:0;visibility:hidden}
.open .small{opacity:0;visibility:hidden}.open .big{opacity:1;visibility:visible;transition:opacity .22s .1s,visibility 0s}
.disc{display:block;border-radius:50%;background:#26262e var(--art) center/cover;box-shadow:inset 0 0 0 1px rgba(255,255,255,.14)}
.small .disc{width:30px;height:30px;flex:none}.small .cf-t1{flex:1}
.eq{display:flex;align-items:flex-end;gap:2px;height:12px;flex:none}
.eq i{width:3px;height:12px;border-radius:1px;background:var(--accent);transform-origin:bottom;transform:scaleY(.3)}
.ring{position:absolute;left:14px;top:14px;width:122px;height:122px}
.ring svg{position:absolute;inset:0;width:100%;height:100%;transform:rotate(-90deg)}
.ring circle{fill:none;stroke-width:3;stroke-linecap:round}.ring .bg{stroke:rgba(255,255,255,.12)}.ring .fg{stroke:var(--accent)}
.ring .disc{position:absolute;inset:10px}
.info{position:absolute;left:152px;right:16px;top:17px}.info .cf-t2{margin-top:2px}.info .cf-line{margin-top:6px}
.ctl{position:absolute;left:146px;right:12px;top:80px;display:flex;align-items:center;gap:4px}.ctl .like{margin-left:auto}
.seek{position:absolute;left:152px;right:16px;bottom:10px;display:grid;grid-template-columns:30px 1fr 30px;align-items:center;gap:6px}
.seek .cf-time:last-child{text-align:right}`,
    mount(root, app) {
      const pill = app.el('div', 'pill cf-solid');
      pill.innerHTML = `<div class="small"><i class="disc"></i><b class="one cf-t1"></b><span class="eq"><i></i><i></i><i></i></span></div>
<div class="big"><div class="ring"><svg viewBox="0 0 122 122" aria-hidden="true"><circle class="bg" cx="61" cy="61" r="58"/><circle class="fg" cx="61" cy="61" r="58" pathLength="100"/></svg><i class="disc"></i></div>
<div class="info"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div>
<div class="ctl"></div><div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div></div>`;
      const $ = (q) => pill.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      const rail = app.drag($('.cf-rail')), fg = $('.fg'), discs = pill.querySelectorAll('.disc'), bars = pill.querySelectorAll('.eq i');
      const [small, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')], [pos, dur] = pill.querySelectorAll('.seek .cf-time');
      root.append(pill);
      let p = '', turn = 0, speed = 0;
      return {
        state(s, t) {
          text(small, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = (s.dur ? clamp(s.pos / s.dur, 0, 1) : 0).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); fg.style.strokeDasharray = `${(k * 100).toFixed(1)} 100`; }
        },
        frame(a, time, dt) {
          speed += ((app.s.playing ? 1 : 0) - speed) * Math.min(1, dt * 3); // it takes a moment to start and to stop
          if (speed < .002) return;
          turn = (turn + dt * 36 * speed) % 360;
          for (const d of discs) d.style.transform = `rotate(${turn.toFixed(1)}deg)`;
          bars.forEach((b, i) => { b.style.transform = `scaleY(${(.3 + (a.bands[3 + i * 6] || 0) * .7 * speed).toFixed(2)})`; });
        },
      };
    },
  });

  // 2. Two round pods joined by a bridge: cover on the left, circular seek dial with play on the right.
  Looks.add('claude', 'island', {
    name: 'Два кола',
    was: 'claude-island-4',
    css: CF.css + `
.wrap{position:relative;width:262px;height:44px;transition:width .34s var(--out),height .34s var(--out)}
.open .wrap{width:468px;height:146px}
.bridge{position:absolute;left:22px;right:22px;top:7px;height:30px;border-radius:15px;transition:left .34s var(--out),right .34s var(--out),top .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .bridge{left:72px;right:72px;top:11px;height:124px;border-radius:20px}
.pod{position:absolute;top:0;width:44px;height:44px;border-radius:50%;transition:width .34s var(--out),height .34s var(--out)}
.open .pod{width:146px;height:146px}
.pl{left:0}.pr{right:0}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .1s,visibility 0s}
.mid-s{left:48px;right:48px;top:7px;height:30px;display:flex;align-items:center;justify-content:center;padding:0 6px}
.mid-s .cf-t1{text-align:center}
.pl .disc{position:absolute;inset:6px;border-radius:50%;background:#26262e var(--art) center/cover;box-shadow:inset 0 0 0 1px rgba(255,255,255,.14);transition:inset .34s var(--out)}
.open .pl .disc{inset:10px}
.pr .eq{position:absolute;inset:0;display:flex;align-items:center;justify-content:center;gap:2.5px}
.eq i{width:2.5px;height:14px;border-radius:1.5px;background:var(--accent);transform:scaleY(.28)}
.dial{position:absolute;inset:0}
.dial>svg{position:absolute;inset:0;width:100%;height:100%;transform:rotate(-90deg)}
.dial circle{fill:none;stroke-width:3.2;stroke-linecap:round}
.dial .bg{stroke:rgba(255,255,255,.12)}.dial .fg{stroke:var(--accent)}
.hit{position:absolute;inset:8px;border-radius:50%}
.knob{position:absolute;left:50%;top:50%;width:0;height:0;pointer-events:none;opacity:0;transition:opacity .14s}
.knob::after{content:"";position:absolute;left:-5px;top:-60px;width:10px;height:10px;border-radius:50%;background:#fff;box-shadow:0 1px 4px rgba(0,0,0,.5)}
.hit:is(:hover,:focus-visible)~.knob{opacity:1}
.dial .cf-main{position:absolute;left:50%;top:50%;width:44px;height:44px;margin:-22px 0 0 -22px}
.dial .cf-main svg.i{width:20px;height:20px}
.mid-b{left:152px;right:152px;top:16px;bottom:16px;display:flex;flex-direction:column;align-items:center;justify-content:space-between;text-align:center;padding:2px 4px}
.mid-b .cf-big{font-size:15px;max-width:100%}.mid-b .cf-t2,.mid-b .cf-line{max-width:100%}
.mid-b .ctl{display:flex;align-items:center;gap:4px}
.mid-b .tm{display:flex;align-items:center;gap:4px}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="bridge cf-solid"></div>
<div class="small mid-s"><b class="one cf-t1"></b></div>
<div class="pod pl cf-solid"><i class="disc"></i></div>
<div class="pod pr cf-solid"><span class="small eq"><i></i><i></i><i></i><i></i></span>
<div class="big dial"><svg viewBox="0 0 146 146" aria-hidden="true"><circle class="bg" cx="73" cy="73" r="56"/><circle class="fg" cx="73" cy="73" r="56" pathLength="100"/></svg><div class="hit"></div><i class="knob"></i></div></div>
<div class="big mid-b"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="ctl"></div><div class="tm cf-time"><span></span><span>/</span><span></span></div><div class="one cf-line"></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.dial').append(app.btn('play', 'cf-btn cf-main'));
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('like', 'cf-btn'), app.btn('next', 'cf-btn'));
      app.drag($('.hit'), { from: circle });
      const fg = $('.fg'), knob = $('.knob'), disc = $('.disc'), bars = wrap.querySelectorAll('.eq i');
      const [sm, big, artist, line] = [$('.mid-s b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const tms = wrap.querySelectorAll('.tm span');
      root.append(wrap);
      let p = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(tms[0], app.fmt(s.pos)); text(tms[2], app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) {
            p = k;
            fg.style.strokeDasharray = `${(k * 100).toFixed(1)} 100`;
            knob.style.transform = `rotate(${(k * 360).toFixed(1)}deg)`;
          }
        },
        frame(a) {
          if (reduced.matches) return;
          const on = app.s.playing;
          if (!root.classList.contains('open')) {
            const v = [a.bass, a.bands[7], a.bands[14], a.high * 1.4];
            bars.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .22 + .78 * clamp(v[i], 0, 1) : .22).toFixed(2)})`; });
          } else {
            disc.style.transform = `scale(${(on ? 1 + a.bass * .025 : 1).toFixed(3)})`;
          }
        },
      };
    },
  });

  // 3. Two-part split card: opening gently detaches the right control stub; thin vertical bars act as the seek strip.
  Looks.add('claude', 'island', {
    name: 'Відривна картка',
    was: 'claude-island-7',
    css: CF.css + `
.wrap{position:relative;width:258px;height:42px;transition:width .34s var(--out),height .34s var(--out)}
.open .wrap{width:468px;height:166px}
.main,.stub{position:absolute;top:0;bottom:0;overflow:hidden;transition:right .34s var(--out),width .34s var(--out),border-radius .34s var(--out),transform .38s var(--out) .06s}
.main{left:0;right:52px;border-radius:16px 6px 6px 16px}
.stub{right:0;width:50px;border-radius:6px 16px 16px 6px;transform-origin:0 100%}
.open .main{right:134px;border-radius:18px 8px 8px 18px}
.open .stub{width:126px;border-radius:8px 18px 18px 8px;transform:translateX(5px) rotate(1.8deg)}
.seam{position:absolute;top:10px;bottom:10px;right:0;width:1px;background:repeating-linear-gradient(rgba(255,255,255,.22) 0 3px,transparent 3px 6px);pointer-events:none}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .1s,visibility 0s}
.m-s{display:flex;align-items:center;gap:9px;padding:0 12px 0 6px}
.m-s .cf-art{width:30px;height:30px;border-radius:8px;flex:none}
.m-s .cf-t1{flex:1}
.s-s{display:flex;align-items:center;justify-content:center;gap:2.5px}
.s-s i{width:2.5px;height:16px;border-radius:1.5px;background:var(--accent);transform:scaleY(.3)}
.m-b{padding:14px 16px 12px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;align-items:center;gap:12px;min-width:0}
.top .cf-art{width:68px;height:68px;border-radius:12px;flex:none}
.meta{flex:1;min-width:0;display:flex;flex-direction:column;gap:2px}
.meta .cf-big{font-size:15.5px}.meta .cf-line{margin-top:4px}
.bars{position:relative;height:26px;display:flex;align-items:flex-end;gap:2.5px;padding:2px 0}
.bars i{flex:1;height:100%;border-radius:1.5px;background:rgba(255,255,255,.18);transform-origin:bottom;pointer-events:none}
.bars i.on{background:var(--accent)}
.bars .cur{position:absolute;left:calc(var(--p,0)*100%);top:0;bottom:0;width:2px;margin-left:-1px;border-radius:1px;background:#fff;opacity:0;transition:opacity .14s;pointer-events:none}
.bars:is(:hover,:focus-visible) .cur{opacity:1}
.tms{display:flex;justify-content:space-between}
.s-b{display:grid;grid-template-columns:1fr 1fr;place-items:center;padding:18px 16px;gap:8px}
.s-b .cf-main{grid-column:1/-1;width:42px;height:42px}.s-b .cf-main svg.i{width:20px;height:20px}
.s-b .like{grid-column:1/-1}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      const barHtml = Array.from({ length: 40 }, () => '<i></i>').join('');
      wrap.innerHTML = `<div class="main cf-solid"><i class="seam"></i>
<div class="small m-s"><i class="cf-art"></i><b class="one cf-t1"></b></div>
<div class="big m-b"><div class="top"><i class="cf-art"></i><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div></div>
<div><div class="bars">${barHtml}<span class="cur"></span></div><div class="tms"><span class="cf-time"></span><span class="cf-time"></span></div></div></div></div>
<div class="stub cf-solid"><div class="small s-s"><i></i><i></i><i></i><i></i><i></i><i></i></div><div class="big s-b"></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.s-b').append(app.btn('play', 'cf-btn cf-main'), app.btn('prev', 'cf-btn'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      const seekEl = app.drag($('.bars'));
      const sBars = wrap.querySelectorAll('.s-s i'), wBars = wrap.querySelectorAll('.bars i');
      const [sm, big, artist, line] = [$('.m-s b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = wrap.querySelectorAll('.tms .cf-time');
      wBars.forEach((b, i) => { b.style.transform = `scaleY(${WAVE[i].toFixed(2)})`; });
      root.append(wrap);
      let p = '', cut = -1;
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const pr = prog(s), k = pr.toFixed(3);
          if (k !== p) { p = k; seekEl.style.setProperty('--p', k); }
          const n = Math.round(pr * wBars.length);
          if (n !== cut) { cut = n; wBars.forEach((b, i) => b.classList.toggle('on', i < n)); }
        },
        frame(a) {
          if (reduced.matches) return;
          const on = app.s.playing;
          if (!root.classList.contains('open')) {
            sBars.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .25 + .75 * clamp(a.bands[i * 4 + 2] * 1.2, 0, 1) : .25).toFixed(2)})`; });
          } else if (on) {
            wBars.forEach((b, i) => { b.style.transform = `scaleY(${(WAVE[i] * (.65 + .35 * clamp(a.bands[i % 32] * 1.2, 0, 1))).toFixed(2)})`; });
          }
        },
      };
    },
  });

  // 4. Karaoke lyric hero: progressive accent sweep over the current line with a hopping dot and muted next line.
  Looks.add('claude', 'island', {
    name: 'Караоке',
    was: 'claude-island-10',
    css: CF.css + `
.pill{position:relative;width:258px;height:40px;border-radius:20px;overflow:hidden;transition:width .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .pill{width:468px;height:176px;border-radius:22px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .1s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 12px 0 6px}
.small .cf-art{width:28px;height:28px;border-radius:50%;flex:none}
.small .cf-t1{flex:1}
.sw{width:40px;height:18px;flex:none}
.sw path,.bw path{fill:none;stroke:var(--accent);stroke-width:1.8;stroke-linecap:round}
.big{padding:12px 16px 10px;display:flex;flex-direction:column;justify-content:space-between}
.hd{display:flex;align-items:center;gap:10px;min-width:0}
.hd .cf-art{width:36px;height:36px;border-radius:9px;flex:none}
.hd .meta{flex:1;min-width:0}
.bw{width:68px;height:22px;flex:none;opacity:.8}
.stage{position:relative;text-align:center;padding:12px 6px 2px}
.sing{font:600 19px/1.28 "Segoe UI Variable Display","Segoe UI",system-ui,sans-serif;letter-spacing:-.01em;--q:0%}
.sing span{display:inline-block;max-width:100%;background:linear-gradient(90deg,var(--accent) var(--q),rgba(255,255,255,.46) var(--q));-webkit-background-clip:text;background-clip:text;color:transparent}
.dot{position:absolute;left:50%;top:4px;width:7px;height:7px;margin-left:-3.5px;border-radius:50%;background:var(--accent);pointer-events:none}
.then{margin-top:3px;text-align:center;opacity:.7}
.ft{display:flex;align-items:center;gap:4px}
.ft .cf-time{width:28px;text-align:center;flex:none}
.ft .cf-rail{flex:1;margin:0 4px}`,
    mount(root, app) {
      const pill = app.el('div', 'pill cf-solid');
      pill.innerHTML = `<div class="small"><i class="cf-art"></i><b class="one cf-t1"></b><svg class="sw" viewBox="0 0 40 18" aria-hidden="true"><path d="M2 9h36"/></svg></div>
<div class="big"><div class="hd"><i class="cf-art"></i><div class="meta"><div class="one cf-t1"></div><div class="one cf-t2"></div></div><svg class="bw" viewBox="0 0 68 22" aria-hidden="true"><path d="M2 11h64"/></svg></div>
<div class="stage"><i class="dot"></i><div class="sing"><span class="one"></span></div><div class="then one cf-t2"></div></div>
<div class="ft"></div></div>`;
      const $ = (q) => pill.querySelector(q);
      const pos = app.el('span', 'cf-time'), rail = app.drag(app.el('div', 'cf-rail')), dur = app.el('span', 'cf-time');
      $('.ft').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'), pos, rail, dur);
      const [sm, hdT, artist, then] = [$('.small b'), $('.hd .cf-t1'), $('.hd .cf-t2'), $('.then')];
      const sing = $('.sing'), words = $('.sing span'), dot = $('.dot'), sw = $('.sw path'), bw = $('.bw path');
      root.append(pill);
      let p = '', seen = '', wide = 220, phase = 0;
      const wave = (w, cy, amp, ph) => {
        let d = '';
        for (let x = 2; x <= w - 2; x += 4) {
          const e = Math.sin(((x - 2) / (w - 4)) * Math.PI);
          const y = cy + Math.sin(x * .22 - ph) * amp * e;
          d += `${x === 2 ? 'M' : 'L'}${x} ${y.toFixed(1)}`;
        }
        return d;
      };
      return {
        state(s, t) {
          text(sm, t.title); text(hdT, t.title); text(artist, t.artist); text(then, s.nextLine || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
          const ln = s.line || '';
          if (ln !== seen) {
            seen = ln;
            text(words, ln);
            wide = Math.min(words.offsetWidth || 220, 420);
            dot.style.visibility = ln ? '' : 'hidden';
          }
        },
        frame(a, time, dt) {
          const on = app.s.playing && !reduced.matches;
          if (on) phase += dt * 5.2;
          if (root.classList.contains('open')) {
            const q = clamp((app.s.pos % 5) / 4.4, 0, 1);
            sing.style.setProperty('--q', `${(q * 100).toFixed(1)}%`);
            if (words.offsetWidth > 20) wide = Math.min(words.offsetWidth, 420);
            const hop = on ? Math.abs(Math.sin(q * Math.PI * 5)) * 7 : 0;
            dot.style.transform = `translate(${((q - .5) * wide).toFixed(1)}px,${(-hop).toFixed(1)}px)`;
            bw.setAttribute('d', wave(68, 11, on ? 1.8 + a.mid * 7 + a.pulse * 2 : .6, phase));
          } else {
            sw.setAttribute('d', wave(40, 9, on ? 1.4 + a.mid * 5.5 + a.pulse * 1.5 : .5, phase));
          }
        },
      };
    },
  });

  // 5. Ultra-slim shade bar that unfolds into two docked panels: player on the left, EQ + lyric on the right.
  Looks.add('claude', 'island', {
    name: 'Згорнутий програвач',
    was: 'claude-s2-island-1',
    css: CF.css + `
.wrap{position:relative;width:274px;height:34px;transition:width .34s var(--out),height .34s var(--out)}
.open .wrap{width:472px;height:164px}
.p1,.p2{position:absolute;top:0;bottom:0;overflow:hidden;border-radius:17px;transition:right .34s var(--out),border-radius .34s var(--out),transform .36s var(--out) .06s,opacity .22s .06s,visibility 0s .22s}
.p1{left:0;right:0}.open .p1{right:182px;border-radius:18px}
.p2{right:0;width:176px;border-radius:18px;opacity:0;visibility:hidden;transform:translateX(-48px)}
.open .p2{opacity:1;visibility:visible;transform:none;transition:transform .36s var(--out) .06s,opacity .24s .06s,visibility 0s}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:8px;padding:0 11px 0 6px}
.small .cf-art{width:22px;height:22px;border-radius:6px;flex:none}
.small .cf-t1{flex:1}
.sp{display:flex;align-items:flex-end;gap:2px;height:12px;flex:none}
.sp i{width:2px;height:12px;border-radius:1px;background:var(--accent);transform-origin:bottom;transform:scaleY(.25)}
.p1 .big{padding:14px 15px 12px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;align-items:center;gap:11px;min-width:0}
.top .cf-art{width:54px;height:54px;border-radius:11px;flex:none}
.meta{flex:1;min-width:0}.meta .cf-big{font-size:15.5px}.meta .cf-t2{margin-top:2px}
.seek{display:grid;grid-template-columns:30px 1fr 30px;align-items:center;gap:6px}
.seek .cf-time:last-child{text-align:right}
.ctl{display:flex;align-items:center;gap:4px}.ctl .like{margin-left:auto}
.p2-in{height:100%;padding:12px;display:flex;flex-direction:column;gap:10px}
.eq{flex:1;display:flex;justify-content:space-between;align-items:stretch;padding:8px 10px;border-radius:11px;background:rgba(255,255,255,.035);box-shadow:inset 0 0 0 1px rgba(255,255,255,.07)}
.eq span{position:relative;width:4px;border-radius:2px;background:rgba(255,255,255,.12)}
.eq i{position:absolute;left:-3px;right:-3px;bottom:0;height:8px;border-radius:3px;background:var(--accent)}
.ly{height:48px;padding:7px 9px;border-radius:11px;background:rgba(255,255,255,.035);box-shadow:inset 0 0 0 1px rgba(255,255,255,.07);display:flex;align-items:center}
.ly div{display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="p2 cf-solid"><div class="p2-in"><div class="eq">${'<span><i></i></span>'.repeat(8)}</div><div class="ly"><div class="cf-line"></div></div></div></div>
<div class="p1 cf-solid"><div class="small"><i class="cf-art"></i><span class="cf-time"></span><b class="one cf-t1"></b><span class="sp">${'<i></i>'.repeat(8)}</span></div>
<div class="big"><div class="top"><i class="cf-art"></i><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div></div>
<div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div>
<div class="ctl"></div></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      const rail = app.drag($('.cf-rail'));
      const sp = wrap.querySelectorAll('.sp i'), eq = wrap.querySelectorAll('.eq i');
      const [smT, sm, big, artist, line] = [$('.small .cf-time'), $('.small b'), $('.cf-big'), $('.cf-t2'), $('.ly div')];
      const [pos, dur] = wrap.querySelectorAll('.seek .cf-time');
      root.append(wrap);
      let p = '';
      return {
        state(s, t) {
          const ps = app.fmt(s.pos);
          text(smT, ps); text(pos, ps); text(dur, app.fmt(s.dur));
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
        },
        frame(a) {
          if (reduced.matches) return;
          const on = app.s.playing;
          if (!root.classList.contains('open')) {
            sp.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .2 + .8 * clamp(a.bands[i * 3 + 1] * 1.2, 0, 1) : .2).toFixed(2)})`; });
          } else {
            eq.forEach((c, i) => { c.style.transform = `translateY(${(on ? -54 * clamp(.18 + a.bands[i * 4] * .85, 0, 1) : -12).toFixed(1)}px)`; });
          }
        },
      };
    },
  });

  // 6. Split capsule: the lid opens, the song card rises out of the case, controls stay on the front base.
  Looks.add('claude', 'island', {
    name: 'Футляр',
    was: 'claude-s2-island-2',
    css: CF.css + `
.wrap{position:relative;width:236px;height:42px;perspective:700px;transition:width .34s var(--out),height .34s var(--out)}
.open .wrap{width:428px;height:184px}
.lid{position:absolute;left:0;right:0;top:0;height:20px;border-radius:21px 21px 4px 4px;transform-origin:50% 0;transition:height .34s var(--out),border-radius .34s var(--out),transform .38s var(--out)}
.open .lid{height:38px;border-radius:24px 24px 8px 8px;transform:rotateX(-16deg)}
.body{position:absolute;left:0;right:0;top:0;bottom:0;border-radius:21px;z-index:3;transition:top .34s var(--out),border-radius .34s var(--out)}
.open .body{top:126px;border-radius:8px 8px 24px 24px}
.seam{position:absolute;left:50%;top:4px;width:28px;height:2.5px;margin-left:-14px;border-radius:2px;background:rgba(255,255,255,.22);z-index:4;transition:opacity .14s}
.open .seam{opacity:0}
.card{position:absolute;left:16px;right:16px;top:16px;height:114px;border-radius:16px 16px 0 0;z-index:2;opacity:0;visibility:hidden;transform:translateY(56px);transition:transform .38s var(--out) .06s,opacity .18s,visibility 0s .2s}
.open .card{opacity:1;visibility:visible;transform:none;transition:transform .4s var(--out) .06s,opacity .22s .06s,visibility 0s}
.card::before{content:"";position:absolute;left:18px;right:18px;top:0;height:2px;border-radius:1px;background:var(--accent);opacity:.8}
.small,.front{position:absolute;inset:0;transition:opacity .16s,visibility 0s .16s}
.small{z-index:4;display:flex;align-items:center;gap:9px;padding:0 13px 0 7px}
.small .cf-art{width:28px;height:28px;border-radius:8px;flex:none}
.small .cf-t1{flex:1}
.dot{width:6px;height:6px;border-radius:50%;background:var(--accent);flex:none}
.open .small{opacity:0;visibility:hidden}
.c-in{height:100%;padding:14px 14px 10px;display:flex;align-items:center;gap:12px}
.c-in .cf-art{width:76px;height:76px;border-radius:12px;flex:none}
.c-r{flex:1;min-width:0;display:flex;flex-direction:column;gap:2px}
.c-r .cf-big{font-size:15.5px}.c-r .cf-line{margin-top:3px}.c-r .cf-rail{margin-top:4px}
.front{top:126px;height:58px;z-index:4;display:flex;align-items:center;justify-content:center;gap:8px;padding:0 18px;opacity:0;visibility:hidden}
.open .front{opacity:1;visibility:visible;transition:opacity .22s .12s,visibility 0s}
.front .cf-time{width:34px}.front .cf-time:first-child{text-align:right}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="lid cf-solid"></div>
<div class="card cf-solid"><div class="c-in"><i class="cf-art"></i><div class="c-r"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div><div class="cf-rail"></div></div></div></div>
<div class="body cf-solid"></div><i class="seam"></i>
<div class="small"><i class="cf-art"></i><b class="one cf-t1"></b><i class="dot"></i></div>
<div class="front"></div>`;
      const $ = (q) => wrap.querySelector(q);
      const pos = app.el('span', 'cf-time'), dur = app.el('span', 'cf-time');
      $('.front').append(pos, app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'), dur);
      const rail = app.drag($('.cf-rail')), dot = $('.dot'), card = $('.card');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      root.append(wrap);
      let p = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
        },
        frame(a) {
          dot.style.opacity = (app.s.playing ? .4 + a.pulse * .6 : .3).toFixed(2);
          if (!reduced.matches && root.classList.contains('open')) {
            card.style.translate = `0 ${(app.s.playing ? -a.bass * 2.5 : 0).toFixed(1)}px`;
          }
        },
      };
    },
  });

  // 7. Screen-edge notch with concave ears; opens downward with a subtle accent wash and live spectrum.
  Looks.add('claude', 'island', {
    name: 'Виріз',
    was: 'claude-s2-island-3',
    css: CF.css + `
.notch{position:relative;margin-top:-8px;width:248px;height:36px;transition:width .34s var(--out),height .34s var(--out)}
.open .notch{width:448px;height:176px}
.ear{position:absolute;top:0;width:14px;height:14px;pointer-events:none}
.ear.l{left:-13.5px;background:radial-gradient(circle at 0 100%,transparent 13.5px,rgb(23 22 27/.96) 14px)}
.ear.r{right:-13.5px;background:radial-gradient(circle at 100% 100%,transparent 13.5px,rgb(23 22 27/.96) 14px)}
.hull{position:absolute;inset:0;border-radius:0 0 18px 18px;overflow:hidden;transition:border-radius .34s var(--out)}
.open .hull{border-radius:0 0 28px 28px}
.wash{position:absolute;left:-20px;top:-20px;width:210px;height:200px;background:radial-gradient(closest-side,var(--accent),transparent);opacity:0;pointer-events:none;transition:opacity .35s}
.open .wash{opacity:.14}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .1s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 12px 0 8px}
.small .cf-art{width:24px;height:24px;border-radius:6px;flex:none}
.small .cf-t1{flex:1}
.wv{display:flex;align-items:center;gap:2.5px;height:16px;flex:none}
.wv i{width:2.5px;height:16px;border-radius:1.5px;background:var(--accent);transform:scaleY(.25)}
.big{padding:16px 20px 14px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;gap:14px;min-width:0}
.top .cf-art{width:96px;height:96px;border-radius:14px;flex:none}
.right{flex:1;min-width:0;display:flex;flex-direction:column;justify-content:space-between}
.meta .cf-t2{margin-top:2px}.meta .cf-line{margin-top:5px}
.ctl{display:flex;align-items:center;gap:4px}
.ctl .wv{margin-left:auto;height:22px}.ctl .wv i{height:22px}
.seek{display:grid;grid-template-columns:30px 1fr 30px;align-items:center;gap:8px}
.seek .cf-time:last-child{text-align:right}`,
    mount(root, app) {
      const notch = app.el('div', 'notch');
      notch.innerHTML = `<i class="ear l"></i><i class="ear r"></i><div class="hull cf-solid"><i class="wash"></i>
<div class="small"><i class="cf-art"></i><b class="one cf-t1"></b><span class="wv">${'<i></i>'.repeat(5)}</span></div>
<div class="big"><div class="top"><i class="cf-art"></i><div class="right"><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div>
<div class="ctl"><span class="wv">${'<i></i>'.repeat(7)}</span></div></div></div>
<div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div></div></div>`;
      const $ = (q) => notch.querySelector(q);
      const ctl = $('.ctl'), wvBig = $('.ctl .wv');
      ctl.insertBefore(app.btn('prev', 'cf-btn'), wvBig);
      ctl.insertBefore(app.btn('play', 'cf-btn cf-main'), wvBig);
      ctl.insertBefore(app.btn('next', 'cf-btn'), wvBig);
      ctl.insertBefore(app.btn('like', 'cf-btn'), wvBig);
      const rail = app.drag($('.cf-rail')), wash = $('.wash');
      const sBars = notch.querySelectorAll('.small .wv i'), bBars = notch.querySelectorAll('.ctl .wv i');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = notch.querySelectorAll('.seek .cf-time');
      root.append(notch);
      let p = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
        },
        frame(a) {
          if (reduced.matches) return;
          const on = app.s.playing;
          if (!root.classList.contains('open')) {
            sBars.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .22 + .78 * clamp(a.bands[i * 5 + 1] * 1.2, 0, 1) : .22).toFixed(2)})`; });
          } else {
            bBars.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .18 + .82 * clamp(a.bands[i * 4 + 1] * 1.2, 0, 1) : .18).toFixed(2)})`; });
            wash.style.transform = `scale(${(on ? .94 + a.bass * .24 : .94).toFixed(3)})`;
          }
        },
      };
    },
  });

  // 8. Horizontal screen paired with a large rotary dial on the right: drag the dial to seek, press its centre to play.
  Looks.add('claude', 'island', {
    name: 'Крутилка',
    was: 'claude-s2-island-5',
    css: CF.css + `
.wrap{position:relative;width:258px;height:44px;transition:width .34s var(--out),height .34s var(--out)}
.open .wrap{width:472px;height:152px}
.scr{position:absolute;left:0;top:4px;bottom:4px;right:18px;border-radius:18px;overflow:hidden;transition:top .34s var(--out),bottom .34s var(--out),right .34s var(--out),border-radius .34s var(--out)}
.open .scr{top:0;bottom:0;right:48px;border-radius:20px}
.hair{position:absolute;left:0;right:0;bottom:0;height:2.5px;background:linear-gradient(90deg,var(--accent) calc(var(--p,0)*100%),rgba(255,255,255,.1) 0);pointer-events:none}
.knob{position:absolute;right:0;top:0;width:44px;height:44px;border-radius:50%;z-index:2;transition:width .34s var(--out),height .34s var(--out),top .34s var(--out)}
.open .knob{width:132px;height:132px;top:10px}
.knob>svg{position:absolute;inset:0;width:100%;height:100%;transform:rotate(-90deg)}
.knob circle{fill:none;stroke-linecap:round}
.knob .bg{stroke:rgba(255,255,255,.12);stroke-width:3}
.knob .fg{stroke:var(--accent);stroke-width:3}
.mk{position:absolute;inset:0;pointer-events:none}
.mk::after{content:"";position:absolute;left:50%;top:6px;width:4px;height:8px;margin-left:-2px;border-radius:2px;background:var(--accent);transition:height .34s var(--out),top .34s var(--out)}
.open .mk::after{top:12px;height:11px}
.hit{position:absolute;inset:0;border-radius:50%;visibility:hidden;pointer-events:none}
.open .hit{visibility:visible;pointer-events:auto}
.knob .cf-main{position:absolute;left:50%;top:50%;width:44px;height:44px;margin:-22px 0 0 -22px;opacity:0;visibility:hidden;transition:opacity .18s,visibility 0s .18s}
.knob .cf-main svg.i{width:20px;height:20px}
.open .knob .cf-main{opacity:1;visibility:visible;transition:opacity .22s .1s,visibility 0s}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .1s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 34px 0 6px}
.small .cf-art{width:24px;height:24px;border-radius:6px;flex:none}
.small .cf-t1{flex:1}
.big{right:92px;padding:15px 14px 16px 15px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;gap:12px;min-width:0}
.top .cf-art{width:76px;height:76px;border-radius:12px;flex:none}
.meta{flex:1;min-width:0;display:flex;flex-direction:column;gap:2px}
.meta .cf-big{font-size:16px}.meta .cf-line{margin-top:6px}
.bot{display:flex;align-items:center;justify-content:space-between;gap:8px}
.ctl{display:flex;align-items:center;gap:4px}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="scr cf-solid"><i class="hair"></i>
<div class="small"><i class="cf-art"></i><b class="one cf-t1"></b></div>
<div class="big"><div class="top"><i class="cf-art"></i><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div></div>
<div class="bot"><div class="tm cf-time"><span></span> / <span></span></div><div class="ctl"></div></div></div></div>
<div class="knob cf-solid"><svg viewBox="0 0 132 132" aria-hidden="true"><circle class="bg" cx="66" cy="66" r="56"/><circle class="fg" cx="66" cy="66" r="56" pathLength="100"/></svg><i class="mk"></i><div class="hit"></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      $('.knob').append(app.btn('play', 'cf-btn cf-main'));
      app.drag($('.hit'), { from: circle });
      const fg = $('.fg'), mk = $('.mk'), hair = $('.hair');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const tms = wrap.querySelectorAll('.tm span');
      root.append(wrap);
      let p = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(tms[0], app.fmt(s.pos)); text(tms[1], app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) {
            p = k;
            hair.style.setProperty('--p', k);
            fg.style.strokeDasharray = `${(k * 100).toFixed(1)} 100`;
            mk.style.transform = `rotate(${(k * 360).toFixed(1)}deg)`;
          }
        },
        frame(a) {
          mk.style.opacity = (app.s.playing ? .55 + a.pulse * .45 : .35).toFixed(2);
        },
      };
    },
  });

  // 9. Low modular touchbar strip: segmented cells with an interactive waveform scrubber on the top row.
  Looks.add('claude', 'island', {
    name: 'Сенсорна смужка',
    was: 'claude-s2-island-6',
    css: CF.css + `
.bar{position:relative;width:278px;height:36px;border-radius:12px;overflow:hidden;transition:width .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .bar{width:478px;height:106px;border-radius:16px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.cell{border-radius:8px;background:rgba(255,255,255,.045);box-shadow:inset 0 0 0 1px rgba(255,255,255,.06)}
.small{display:flex;align-items:stretch;gap:4px;padding:4px}
.small .cf-art{width:28px;height:28px;border-radius:7px;flex:none}
.small .tit{flex:1;min-width:0;display:flex;align-items:center;padding:0 10px}
.small .eq{width:44px;display:flex;align-items:center;justify-content:center;gap:2.5px;flex:none}
.small .eq i{width:2.5px;height:15px;border-radius:1.5px;background:var(--accent);transform:scaleY(.25)}
.big{display:grid;grid-template:46px 42px/92px 36px 44px 36px 1fr 36px;gap:5px;padding:6px}
.big .cf-art{grid-row:1/3;width:100%;height:100%;border-radius:10px}
.big .bcell{display:grid;place-items:center}
.song{position:relative;display:flex;align-items:center;gap:2px;padding:0 8px}
.song i{flex:1;height:26px;border-radius:1.5px;background:rgba(255,255,255,.18);pointer-events:none}
.song i.on{background:var(--accent)}
.song .cur{position:absolute;left:calc(8px + var(--p,0)*(100% - 16px));top:6px;bottom:6px;width:2px;margin-left:-1px;border-radius:1px;background:#fff;opacity:0;transition:opacity .14s;pointer-events:none}
.song:is(:hover,:focus-visible) .cur{opacity:1}
.nm{grid-column:2/7;display:flex;align-items:center;gap:10px;padding:0 11px;min-width:0}
.nm .tx{flex:0 1 44%;min-width:0}
.nm .cf-line{flex:1;text-align:right}
.nm .tm{flex:none}`,
    mount(root, app) {
      const bar = app.el('div', 'bar cf-solid');
      bar.innerHTML = `<div class="small"><i class="cf-art"></i><div class="cell tit"><b class="one cf-t1"></b></div><div class="cell eq">${'<i></i>'.repeat(6)}</div></div>
<div class="big"><i class="cf-art"></i><div class="cell bcell b1"></div><div class="cell bcell b2"></div><div class="cell bcell b3"></div>
<div class="cell song">${'<i></i>'.repeat(42)}<span class="cur"></span></div><div class="cell bcell b4"></div>
<div class="cell nm"><div class="tx"><div class="one cf-t1"></div><div class="one cf-t2"></div></div><div class="one cf-line"></div><span class="tm cf-time"><span></span> / <span></span></span></div></div>`;
      const $ = (q) => bar.querySelector(q);
      $('.b1').append(app.btn('prev', 'cf-btn'));
      $('.b2').append(app.btn('play', 'cf-btn cf-main'));
      $('.b3').append(app.btn('next', 'cf-btn'));
      $('.b4').append(app.btn('like', 'cf-btn'));
      const song = app.drag($('.song'));
      const sBars = bar.querySelectorAll('.eq i'), wBars = bar.querySelectorAll('.song i');
      const [sm, big, artist, line] = [$('.small b'), $('.nm .cf-t1'), $('.nm .cf-t2'), $('.nm .cf-line')];
      const tms = bar.querySelectorAll('.tm span');
      wBars.forEach((b, i) => { b.style.transform = `scaleY(${WAVE[i].toFixed(2)})`; });
      root.append(bar);
      let p = '', cut = -1;
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(tms[0], app.fmt(s.pos)); text(tms[1], app.fmt(s.dur));
          const pr = prog(s), k = pr.toFixed(3);
          if (k !== p) { p = k; song.style.setProperty('--p', k); }
          const n = Math.round(pr * wBars.length);
          if (n !== cut) { cut = n; wBars.forEach((b, i) => b.classList.toggle('on', i < n)); }
        },
        frame(a) {
          if (reduced.matches) return;
          const on = app.s.playing;
          if (!root.classList.contains('open')) {
            sBars.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .2 + .8 * clamp(a.bands[i * 5 + 1] * 1.2, 0, 1) : .2).toFixed(2)})`; });
          } else if (on) {
            wBars.forEach((b, i) => { b.style.transform = `scaleY(${(WAVE[i] * (.65 + .35 * clamp(a.bands[(i * 3) % 32] * 1.2, 0, 1))).toFixed(2)})`; });
          }
        },
      };
    },
  });

  // 10. Compact card with a circular control wheel that glides from left to right as the island opens.
  Looks.add('claude', 'island', {
    name: 'Колесо керування',
    was: 'claude-s2-island-9',
    css: CF.css + `
.wrap{position:relative;width:220px;height:44px;transition:width .34s var(--out),height .34s var(--out)}
.open .wrap{width:418px;height:166px}
.back{position:absolute;left:10px;right:10px;top:6px;bottom:-4px;border-radius:18px;background:rgba(16,15,20,.78);box-shadow:inset 0 0 0 1px rgba(255,255,255,.08);transition:bottom .34s var(--out),border-radius .34s var(--out)}
.open .back{bottom:-6px;border-radius:22px}
.pl{position:absolute;inset:0;border-radius:22px;overflow:hidden;transition:border-radius .34s var(--out)}
.open .pl{border-radius:24px}
.ring{position:absolute;left:5px;top:5px;width:34px;height:34px;border-radius:50%;background:rgba(255,255,255,.05);box-shadow:inset 0 0 0 1px rgba(255,255,255,.14);transition:left .36s var(--out),top .36s var(--out),width .36s var(--out),height .36s var(--out)}
.open .ring{left:264px;top:14px;width:138px;height:138px;background:rgba(255,255,255,.04)}
.ring .cov{position:absolute;inset:3px;border-radius:50%;background:#26262e var(--art) center/cover;transition:opacity .16s}
.open .ring .cov{opacity:0}
.ring .hub{position:absolute;left:50%;top:50%;width:48px;height:48px;margin:-24px 0 0 -24px;border-radius:50%;background:rgba(255,255,255,.06);box-shadow:inset 0 0 0 1px rgba(255,255,255,.1);opacity:0;transition:opacity .2s .1s}
.open .ring .hub{opacity:1}
.ring .cf-btn{position:absolute;opacity:0;visibility:hidden;transition:opacity .18s,visibility 0s .18s,background-color .14s,color .14s,scale .1s}
.open .ring .cf-btn{opacity:1;visibility:visible;transition:opacity .22s .12s,visibility 0s,background-color .14s,color .14s,scale .1s}
.ring .like{left:54px;top:8px}.ring .prev{left:8px;top:54px}.ring .next{right:8px;top:54px}
.ring .cf-main{left:50%;top:50%;width:42px;height:42px;margin:-21px 0 0 -21px}
.ring .cf-main svg.i{width:19px;height:19px}
.ring .pulse{position:absolute;left:50%;bottom:13px;width:6px;height:6px;margin-left:-3px;border-radius:50%;background:var(--accent);opacity:0;transition:opacity .2s .12s}
.open .ring .pulse{opacity:.85}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .1s,visibility 0s}
.small{display:flex;align-items:center;gap:8px;padding:0 13px 0 46px}
.small .cf-t1{flex:1}
.small .dot{width:6px;height:6px;border-radius:50%;background:var(--accent);flex:none}
.big{right:164px;padding:16px 6px 14px 16px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;align-items:center;gap:11px;min-width:0}
.top .cf-art{width:64px;height:64px;border-radius:12px;flex:none}
.meta{flex:1;min-width:0}.meta .cf-big{font-size:15.5px}.meta .cf-t2{margin-top:2px}
.seek{display:grid;grid-template-columns:28px 1fr 28px;align-items:center;gap:6px}
.seek .cf-time:last-child{text-align:right}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<i class="back"></i><div class="pl cf-solid">
<div class="small"><b class="one cf-t1"></b><i class="dot"></i></div>
<div class="big"><div class="top"><i class="cf-art"></i><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div></div>
<div class="one cf-line"></div>
<div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div></div></div>
<div class="ring"><i class="cov"></i><i class="hub"></i><i class="pulse"></i></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.ring').append(app.btn('like', 'cf-btn'), app.btn('prev', 'cf-btn'), app.btn('next', 'cf-btn'), app.btn('play', 'cf-btn cf-main'));
      const rail = app.drag($('.cf-rail')), dot = $('.small .dot'), hub = $('.hub'), pulse = $('.pulse');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = wrap.querySelectorAll('.seek .cf-time');
      root.append(wrap);
      let p = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
        },
        frame(a) {
          const on = app.s.playing;
          dot.style.opacity = (on ? .4 + a.pulse * .6 : .3).toFixed(2);
          pulse.style.opacity = (on ? .35 + a.pulse * .65 : .25).toFixed(2);
          if (!reduced.matches && root.classList.contains('open')) {
            hub.style.transform = `scale(${(on ? 1 + a.pulse * .07 : 1).toFixed(3)})`;
          }
        },
      };
    },
  });

  // 11. Broadcast lower-third: slanted Cueflow plates slide in one after another from the left.
  Looks.add('claude', 'island', {
    name: 'Ефірна плашка',
    was: 'claude-s3-island-3',
    css: CF.css + `
.wrap{position:relative;width:270px;height:38px;transition:width .34s var(--out),height .34s var(--out)}
.open .wrap{width:472px;height:176px}
.sl{transform:skewX(-10deg)}.sl>.un{transform:skewX(10deg)}
.small,.big{position:absolute;inset:0;transition:opacity .16s,visibility 0s .16s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .2s .06s,visibility 0s}
.small{display:flex;align-items:stretch;gap:4px;padding:0 6px}
.s-dot{width:28px;border-radius:8px;display:grid;place-items:center;flex:none}
.s-dot i{width:7px;height:7px;border-radius:50%;background:var(--accent)}
.s-bar{flex:1;min-width:0;border-radius:8px;border-right:3px solid var(--accent);overflow:hidden}
.s-bar .un{height:100%;display:flex;align-items:center;gap:9px;padding:0 12px 0 6px}
.s-bar .cf-art{width:26px;height:26px;border-radius:6px;flex:none}
.s-bar .cf-t1{flex:1}
.big>*{position:absolute;opacity:0;transform:skewX(-10deg) translateX(-28px);transition:transform .32s var(--out),opacity .22s}
.open .big>*{opacity:1;transform:skewX(-10deg) translateX(0)}
.open .p-pic{transition-delay:.04s}.open .p-nm{transition-delay:.08s}.open .p-ar{transition-delay:.12s}
.open .p-ctl{transition-delay:.16s}.open .p-sb{transition-delay:.2s}
.p-pic{left:14px;top:6px;width:112px;height:112px;border-radius:14px;overflow:hidden;z-index:2}
.p-pic .un{width:136px;height:116px;margin:-2px -12px;background:#26262e var(--art) center/cover}
.p-nm{left:134px;right:12px;top:6px;height:40px;border-radius:10px;border-right:3px solid var(--accent)}
.p-nm .un{height:100%;display:flex;align-items:center;padding:0 16px}
.p-ar{left:134px;right:24px;top:50px;height:26px;border-radius:8px}
.p-ar .un{height:100%;display:flex;align-items:center;justify-content:space-between;gap:8px;padding:0 14px}
.p-ar i{width:6px;height:6px;border-radius:50%;background:var(--accent);flex:none}
.p-ctl{left:134px;right:18px;top:80px;height:40px;border-radius:10px}
.p-ctl .un{height:100%;display:flex;align-items:center;gap:4px;padding:0 12px}
.p-ctl .tm{margin-left:auto;white-space:nowrap}
.p-sb{left:10px;right:20px;bottom:4px;height:44px;border-radius:10px;border-left:3px solid var(--accent)}
.p-sb .un{height:100%;padding:5px 14px 3px;display:flex;flex-direction:column;justify-content:space-between}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="small"><div class="sl s-dot cf-solid"><i class="un"></i></div><div class="sl s-bar cf-solid"><div class="un"><i class="cf-art"></i><b class="one cf-t1"></b></div></div></div>
<div class="big"><div class="sl p-pic cf-solid"><div class="un"></div></div>
<div class="sl p-nm cf-solid"><div class="un"><div class="one cf-big"></div></div></div>
<div class="sl p-ar cf-solid"><div class="un"><div class="one cf-t2"></div><i></i></div></div>
<div class="sl p-ctl cf-solid"><div class="un"><span class="tm cf-time"><span></span> / <span></span></span></div></div>
<div class="sl p-sb cf-solid"><div class="un"><div class="one cf-line"></div><div class="cf-rail"></div></div></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      const cu = $('.p-ctl .un'), tm = $('.p-ctl .tm');
      cu.insertBefore(app.btn('prev', 'cf-btn'), tm);
      cu.insertBefore(app.btn('play', 'cf-btn cf-main'), tm);
      cu.insertBefore(app.btn('next', 'cf-btn'), tm);
      cu.insertBefore(app.btn('like', 'cf-btn'), tm);
      const rail = app.drag($('.cf-rail'));
      const d1 = $('.s-dot i'), d2 = $('.p-ar i');
      const [sm, big, artist, line] = [$('.s-bar b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const tms = wrap.querySelectorAll('.tm span');
      root.append(wrap);
      let p = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(tms[0], app.fmt(s.pos)); text(tms[1], app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
        },
        frame(a) {
          const o = (app.s.playing ? .35 + a.pulse * .65 : .28).toFixed(2);
          d1.style.opacity = d2.style.opacity = o;
        },
      };
    },
  });
})();
