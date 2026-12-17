'use strict';
// Version 5: the picked looks in Cueflow's own style (see CONTRACT.md, "Version 5"). Same order as looks/v5-order.txt.
(() => {
  const text = (n, v) => { if (n.textContent !== v) n.textContent = v; };
  const prog = (s) => (s.dur ? clamp(s.pos / s.dur, 0, 1) : 0);
  const many = (n, f) => Array.from({ length: n }, (_, i) => f(i)).join('');

  // Split-flap card: only writes and animates when the string changes.
  function flip(n, value, animate) {
    const old = n.dataset.v;
    if (old === value) return;
    n.dataset.v = value;
    n.replaceChildren();
    for (const cl of ['up', 'down', 'fall', 'land']) {
      if ((cl === 'fall' || cl === 'land') && (old == null || !animate || reduced.matches)) continue;
      const half = el('div', cl);
      half.append(el('span', 'one', cl === 'fall' ? old : value));
      n.append(half);
    }
    n.append(el('i'));
    n.setAttribute('aria-label', value);
  }

  // 1. Split-flap departure board: title and clock cards fold down on change, with a quiet 5-bar level meter.
  Looks.add('codex', 'island', {
    name: 'Перекидне табло',
    was: 'codex-island-1',
    css: CF.css + `
.pod{position:relative;width:264px;height:42px;border-radius:14px;overflow:hidden;transition:width .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .pod{width:452px;height:176px;border-radius:18px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 11px 0 6px}
.small .cf-art{width:30px;height:30px;border-radius:8px;flex:none}
.small .flap{flex:1;min-width:0;height:26px;--lh:26px;font-size:12.5px;font-weight:600}
.s-eq{display:flex;align-items:flex-end;gap:2px;height:12px;flex:none}
.s-eq i{width:2.5px;height:12px;border-radius:1px;background:var(--accent);transform-origin:bottom;transform:scaleY(.28)}
.flap{position:relative;perspective:240px;border-radius:6px;background:#1e1d25;box-shadow:inset 0 0 0 1px rgba(255,255,255,.1);line-height:var(--lh,32px);color:var(--text)}
.flap>div{position:absolute;inset:0 0 50%;overflow:hidden;background:#25242e;border-radius:6px 6px 1px 1px;transform-origin:bottom}
.flap .down,.flap .land{inset:50% 0 0;transform-origin:top;border-radius:1px 1px 6px 6px;background:#1e1d26}
.flap span{position:absolute;left:8px;right:8px;top:0;height:var(--lh,32px);line-height:var(--lh,32px)}.flap :is(.down,.land) span{top:-100%}
.flap i{position:absolute;left:0;right:0;top:50%;height:1px;background:rgba(0,0,0,.72);box-shadow:0 1px 0 rgba(255,255,255,.06);pointer-events:none}
.fall{animation:fall .15s ease-in forwards}.land{animation:land .18s .15s ease-out both}
@keyframes fall{to{transform:rotateX(-90deg)}}@keyframes land{from{transform:rotateX(90deg)}80%{transform:rotateX(-5deg)}}
.big{padding:14px 16px 13px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;gap:12px;min-width:0}
.top .cf-art{width:72px;height:72px;border-radius:12px;flex:none}
.mid{flex:1;min-width:0;display:flex;flex-direction:column;gap:4px}
.mid .flap{height:30px;--lh:30px;font:600 15px/30px "Segoe UI Variable Display","Segoe UI",system-ui,sans-serif}
.side{display:flex;flex-direction:column;align-items:center;justify-content:space-between;flex:none}
.vents{display:flex;gap:3px;height:28px;width:30px;align-items:flex-end}
.vents i{flex:1;height:100%;border-radius:1.5px;background:rgba(255,255,255,.08);display:flex;align-items:flex-end;overflow:hidden}
.vents b{width:100%;height:100%;background:var(--accent);transform-origin:bottom;transform:scaleY(.2)}
.bot{display:flex;align-items:center;justify-content:space-between;gap:10px}
.bot .flap{width:58px;height:28px;--lh:28px;text-align:center;font-size:12px;font-weight:600;font-variant-numeric:tabular-nums;color:var(--muted)}
.bot .flap.pos{color:var(--text)}
.ctl{display:flex;align-items:center;gap:6px}`,
    mount(root, app) {
      const pod = app.el('div', 'pod cf-solid');
      pod.innerHTML = `<div class="small"><i class="cf-art"></i><div class="flap s-tit"></div><span class="s-eq"><i></i><i></i><i></i></span></div>
<div class="big"><div class="top"><i class="cf-art"></i><div class="mid"><div class="flap b-tit"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div>
<div class="side"><div class="vents">${many(5, () => '<i><b></b></i>')}</div></div></div>
<div class="cf-rail"></div>
<div class="bot"><div class="flap pos"></div><div class="ctl"></div><div class="flap dur"></div></div></div>`;
      const $ = (q) => pod.querySelector(q);
      $('.side').prepend(app.btn('like', 'cf-btn'));
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'));
      const rail = app.drag($('.cf-rail'));
      const [sTit, bTit, fPos, fDur] = [$('.s-tit'), $('.b-tit'), $('.pos'), $('.dur')];
      const [artist, line] = [$('.cf-t2'), $('.cf-line')];
      const sEq = pod.querySelectorAll('.s-eq i'), vents = pod.querySelectorAll('.vents b');
      root.append(pod);
      let p = '';
      return {
        state(s, t) {
          const open = root.classList.contains('open');
          flip(sTit, t.title, !open);
          flip(bTit, t.title, open);
          flip(fPos, app.fmt(s.pos), open);
          flip(fDur, app.fmt(s.dur), open);
          text(artist, t.artist); text(line, s.line || '');
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
        },
        frame(a) {
          if (reduced.matches) return;
          const on = app.s.playing;
          if (!root.classList.contains('open')) {
            sEq.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .25 + .75 * clamp(a.bands[3 + i * 7] * 1.2, 0, 1) : .25).toFixed(2)})`; });
          } else {
            vents.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .12 + .88 * clamp(a.bands[i * 5 + 1] * 1.3, 0, 1) : .12).toFixed(2)})`; });
          }
        },
      };
    },
  });

  // 2. Folded pocket: on open, the song card rises out of a front sheath holding the lyric line and like button.
  Looks.add('codex', 'island', {
    name: 'Кишеня',
    was: 'codex-island-2',
    css: CF.css + `
.wrap{position:relative;width:258px;height:42px;transition:width .36s var(--out),height .36s var(--out)}
.open .wrap{width:454px;height:184px}
.small{position:absolute;inset:0;border-radius:14px;overflow:hidden;display:flex;align-items:center;gap:9px;padding:0 10px 0 12px;transition:opacity .16s,visibility 0s .16s}
.small::before{content:"";position:absolute;left:0;top:0;bottom:0;width:3px;background:var(--accent)}
.small .cf-t1{flex:1}
.small .cf-art{width:28px;height:28px;border-radius:7px;flex:none}
.s-eq{display:flex;align-items:flex-end;gap:2px;height:12px;flex:none}
.s-eq i{width:2.5px;height:12px;border-radius:1px;background:var(--accent);transform-origin:bottom;transform:scaleY(.28)}
.open .small{opacity:0;visibility:hidden}
.big{position:absolute;inset:0;opacity:0;visibility:hidden;transition:opacity .2s,visibility 0s .2s}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .06s,visibility 0s}
.back{position:absolute;left:0;right:0;top:40px;bottom:0;border-radius:18px;background:rgb(16 15 20/.96);box-shadow:inset 0 0 0 1px rgba(255,255,255,.1),var(--shadow)}
.card{position:absolute;left:16px;right:16px;top:0;height:142px;border-radius:16px;padding:12px 15px 18px;display:flex;gap:14px;transform:translateY(42px);transition:transform .38s var(--out) .04s}
.open .card{transform:none}
.c-l{flex:1;min-width:0;display:flex;flex-direction:column;justify-content:space-between}
.meta .cf-big{font-size:16px}.meta .cf-t2{margin-top:2px}
.ctl{display:flex;align-items:center;gap:4px}
.seek{display:grid;grid-template-columns:28px 1fr 28px;align-items:center;gap:6px}
.seek .cf-time:last-child{text-align:right}
.card .cf-art{width:92px;height:92px;border-radius:12px;flex:none;align-self:center}
.pocket{position:absolute;left:0;right:0;bottom:0;height:48px;border-radius:10px 10px 18px 18px;z-index:3;display:flex;align-items:center;gap:10px;padding:4px 12px 2px 18px}
.pocket::before{content:"";position:absolute;left:22%;right:22%;top:0;height:2px;border-radius:1px;background:var(--accent);opacity:.65}
.pocket .cf-line{flex:1;text-align:center}
.pocket .like{flex:none}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="small cf-solid"><span class="s-eq"><i></i><i></i><i></i></span><b class="one cf-t1"></b><i class="cf-art"></i></div>
<div class="big"><div class="back"></div>
<div class="card cf-solid"><div class="c-l"><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div><div class="ctl"></div>
<div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div></div><i class="cf-art"></i></div>
<div class="pocket cf-solid"><div class="one cf-line"></div></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'));
      const likeBtn = app.btn('like', 'cf-btn');
      $('.pocket').append(likeBtn);
      const rail = app.drag($('.cf-rail'));
      const sEq = wrap.querySelectorAll('.s-eq i');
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
          if (reduced.matches) return;
          const on = app.s.playing;
          if (!root.classList.contains('open')) {
            sEq.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .25 + .75 * clamp(a.bands[2 + i * 6] * 1.2, 0, 1) : .25).toFixed(2)})`; });
          } else {
            likeBtn.style.transform = `scale(${(on ? 1 + a.pulse * .08 : 1).toFixed(3)})`;
          }
        },
      };
    },
  });

  // 3. Graduated precision scale: upper player housing sits over a ruler beam with a sliding vernier carriage.
  const TICKS = many(49, (i) => `<line x1="${(i * 7 + 2).toFixed(1)}" y1="0" x2="${(i * 7 + 2).toFixed(1)}" y2="${i % 8 === 0 ? 11 : i % 4 === 0 ? 7 : 4}"/>`);
  Looks.add('codex', 'island', {
    name: 'Шкала',
    was: 'codex-island-3',
    css: CF.css + `
.wrap{position:relative;width:268px;height:42px;transition:width .34s var(--out),height .34s var(--out)}
.open .wrap{width:468px;height:172px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{border-radius:12px;overflow:hidden;display:flex;align-items:center;gap:9px;padding:0 11px 4px 6px}
.small .cf-art{width:28px;height:28px;border-radius:7px;flex:none}
.small .cf-t1{flex:1}
.small .dot{width:6px;height:6px;border-radius:50%;background:var(--accent);flex:none}
.s-ruler{position:absolute;left:42px;right:12px;bottom:0;height:6px;background:repeating-linear-gradient(90deg,rgba(255,255,255,.22) 0 1px,transparent 1px 6px)}
.s-mark{position:absolute;left:calc(var(--p,0)*100%);bottom:0;width:2px;height:7px;margin-left:-1px;background:var(--accent)}
.head{position:absolute;left:0;right:0;top:0;height:110px;border-radius:18px 18px 8px 8px;padding:12px 14px 10px;display:flex;flex-direction:column;justify-content:space-between}
.h-top{display:flex;align-items:center;gap:11px;min-width:0}
.h-top .cf-art{width:56px;height:56px;border-radius:10px;flex:none}
.meta{flex:1;min-width:0}.meta .cf-big{font-size:15.5px}.meta .cf-t2{margin-top:2px}
.ctl{display:flex;align-items:center;gap:3px;flex:none}
.ly{padding:4px 10px;border-radius:8px;background:rgba(255,255,255,.04);box-shadow:inset 0 0 0 1px rgba(255,255,255,.06);text-align:center}
.beam{position:absolute;left:10px;right:10px;top:114px;height:54px;border-radius:8px 8px 16px 16px;padding:0 14px;display:grid;grid-template-columns:34px 1fr 34px;align-items:center;gap:10px;transform:translateX(-18px) scaleX(.86);transition:transform .36s var(--out) .06s}
.open .beam{transform:none}
.beam .cf-time:last-child{text-align:right}
.scale{position:relative;height:40px;display:flex;align-items:center}
.scale svg{position:absolute;left:0;top:2px;width:100%;height:12px;stroke:rgba(255,255,255,.26);stroke-width:1;pointer-events:none}
.track{position:relative;width:100%;height:3px;margin-top:12px;border-radius:2px;background:rgba(255,255,255,.16);overflow:hidden;pointer-events:none}
.fill{height:100%;width:calc(var(--p,0)*100%);background:var(--accent)}
.jaw{position:absolute;left:calc(var(--p,0)*100%);top:5px;width:18px;height:30px;margin-left:-9px;border-radius:5px;background:rgba(255,255,255,.1);box-shadow:inset 0 0 0 1px rgba(255,255,255,.32);pointer-events:none;transition:transform .14s}
.jaw::after{content:"";position:absolute;left:50%;top:3px;bottom:3px;width:2px;margin-left:-1px;border-radius:1px;background:var(--accent)}
.scale:is(:hover,:focus-visible) .jaw{transform:scale(1.1)}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="small cf-solid"><i class="cf-art"></i><b class="one cf-t1"></b><i class="dot"></i><div class="s-ruler"><i class="s-mark"></i></div></div>
<div class="big"><div class="head cf-solid"><div class="h-top"><i class="cf-art"></i><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div><div class="ctl"></div></div><div class="ly"><div class="one cf-line"></div></div></div>
<div class="beam cf-solid"><span class="cf-time"></span><div class="scale"><svg viewBox="0 0 340 12" preserveAspectRatio="none" aria-hidden="true">${TICKS}</svg><div class="track"><div class="fill"></div></div><i class="jaw"></i></div><span class="cf-time"></span></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      const scaleEl = app.drag($('.scale')), sMark = $('.s-mark'), dot = $('.dot');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = wrap.querySelectorAll('.beam .cf-time');
      root.append(wrap);
      let p = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; scaleEl.style.setProperty('--p', k); sMark.style.setProperty('--p', k); }
        },
        frame(a) {
          dot.style.opacity = (app.s.playing ? .4 + a.pulse * .6 : .28).toFixed(2);
        },
      };
    },
  });

  // 4. Kinetic beat-tile module: an abstract geometric rhythm buddy steps left/right and hops on every beat.
  Looks.add('codex', 'island', {
    name: 'Ритм-плитка',
    was: 'codex-island-4',
    css: CF.css + `
.pod{position:relative;width:258px;height:42px;border-radius:14px;overflow:hidden;transition:width .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .pod{width:448px;height:178px;border-radius:18px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 6px 0 7px}
.s-tile{width:28px;height:28px;border-radius:8px;background:rgba(255,255,255,.045);box-shadow:inset 0 0 0 1px rgba(255,255,255,.08);display:flex;align-items:center;justify-content:center;gap:3px;flex:none}
.s-tile i{width:4px;height:10px;border-radius:2px;background:var(--accent)}
.s-tile i:nth-child(2){height:14px;background:#fff}
.small .cf-t1{flex:1}
.small .cf-art{width:28px;height:28px;border-radius:8px;flex:none}
.big{padding:14px 16px 12px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;gap:12px;min-width:0}
.top .cf-art{width:84px;height:84px;border-radius:12px;flex:none}
.mid{flex:1;min-width:0;display:flex;flex-direction:column;justify-content:space-between;padding:2px 0}
.meta .cf-big{font-size:15.5px}.meta .cf-t2{margin-top:2px}
.ctl{display:flex;align-items:center;gap:4px}
.yard{position:relative;width:84px;height:84px;border-radius:14px;padding:10px;background:rgba(255,255,255,.035);box-shadow:inset 0 0 0 1px rgba(255,255,255,.08);flex:none;display:grid;grid-template:repeat(3,1fr)/repeat(3,1fr);gap:5px}
.yard i{border-radius:5px;background:rgba(255,255,255,.07);transition:background-color .16s,transform .16s var(--out),opacity .16s}
.yard i.mid{background:rgba(255,255,255,.16)}
.yard i.hot{background:var(--accent)}
.paused .yard i.hot{background:rgba(255,255,255,.22)}
.seek{display:grid;grid-template-columns:30px 1fr 30px;align-items:center;gap:8px}
.seek .cf-time:last-child{text-align:right}
.big .cf-line{text-align:center}`,
    mount(root, app) {
      const pod = app.el('div', 'pod cf-solid');
      pod.innerHTML = `<div class="small"><div class="s-tile"><i></i><i></i><i></i></div><b class="one cf-t1"></b><i class="cf-art"></i></div>
<div class="big"><div class="top"><i class="cf-art"></i><div class="mid"><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div><div class="ctl"></div></div>
<div class="yard">${many(9, () => '<i></i>')}</div></div>
<div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div>
<div class="one cf-line"></div></div>`;
      const $ = (q) => pod.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      const rail = app.drag($('.cf-rail'));
      const sBars = pod.querySelectorAll('.s-tile i');
      const tiles = pod.querySelectorAll('.yard i');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = pod.querySelectorAll('.seek .cf-time');
      root.append(pod);
      const PATH = [3, 1, 5, 7];
      let p = '', spring = 0, step = 0;
      const paint = () => {
        const a = PATH[step % 4], b = PATH[(step + 2) % 4];
        tiles.forEach((t, i) => {
          t.classList.toggle('hot', i === a || i === 4);
          t.classList.toggle('mid', i === b);
        });
      };
      paint();
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
        },
        frame(a, time, dt) {
          if (reduced.matches) return;
          if (a.beat && app.s.playing) { step = (step + 1) % 4; paint(); }
          spring += ((app.s.playing ? a.pulse : 0) - spring) * (1 - Math.exp(-dt * 16));
          const dir = step % 2 ? 1 : -1;
          if (!root.classList.contains('open')) {
            const on = app.s.playing;
            sBars.forEach((b, i) => { b.style.transform = `translateY(${(on ? -spring * (i === 1 ? 3 : 2) * (i === 0 ? dir : i === 2 ? -dir : 1) : 0).toFixed(1)}px)`; });
          } else {
            const sc = (1 + spring * .14).toFixed(3), lift = (-spring * 2.5).toFixed(1);
            tiles[4].style.transform = `scale(${sc})`;
            tiles[PATH[step % 4]].style.transform = `translateY(${lift}px) scale(${(1 + spring * .1).toFixed(3)})`;
            tiles[PATH[(step + 3) % 4]].style.transform = '';
          }
        },
      };
    },
  });

  // 5. Hairline architectural grid: structural guides trace in on open, with a rotating geometric compass ring.
  const GUIDE = `<svg class="grid" viewBox="0 0 456 180" aria-hidden="true">
<g class="bg"><path d="M12 10h432v160H12zM306 10v160M12 142h294M12 64h294"/></g>
<g class="tr"><path pathLength="1" d="M322 22h108v108H322zM316 148h120M18 16h10M18 16v10M438 164h-10M438 164v-10"/>
<circle pathLength="1" cx="256" cy="96" r="19"/></g></svg>`;
  Looks.add('codex', 'island', {
    name: 'Креслення',
    was: 'codex-island-7',
    css: CF.css + `
.pod{position:relative;width:262px;height:42px;border-radius:12px;overflow:hidden;transition:width .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .pod{width:456px;height:180px;border-radius:16px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 7px 0 9px}
.dial-s{width:24px;height:24px;flex:none}
.dial-s circle,.dial-b circle{fill:none;stroke:rgba(255,255,255,.22);stroke-width:1.2}
.dial-s .ndl,.dial-b .ndl{stroke:var(--accent);stroke-width:1.8;stroke-linecap:round;transform-origin:center}
.small .cf-t1{flex:1}
.small .cf-art{width:28px;height:28px;border-radius:7px;flex:none}
.grid{position:absolute;inset:0;width:100%;height:100%;fill:none;pointer-events:none}
.grid .bg{stroke:rgba(255,255,255,.07);stroke-width:1}
.grid .tr{stroke:rgba(255,255,255,.18);stroke-width:1}
.open .grid .tr>*{stroke-dasharray:1;animation:plot .42s .06s var(--out) backwards}
@keyframes plot{from{stroke-dashoffset:1}}
.big>*:not(.grid){position:absolute}
.meta{left:22px;top:16px;right:194px}.meta .cf-big{font-size:15.5px}.meta .cf-t2{margin-top:2px}
.big .like{left:266px;top:20px}
.ctl{left:18px;top:78px;display:flex;align-items:center;gap:4px}
.dial-b{left:236px;top:76px;width:40px;height:40px;pointer-events:none}
.seek{left:22px;width:274px;top:116px;display:grid;grid-template-columns:28px 1fr 28px;align-items:center;gap:6px}
.seek .cf-time:last-child{text-align:right}
.big .cf-art{right:26px;top:22px;width:108px;height:108px;border-radius:12px}
.big .cf-line{left:22px;width:274px;bottom:14px}`,
    mount(root, app) {
      const pod = app.el('div', 'pod cf-solid');
      pod.innerHTML = `<div class="small"><svg class="dial-s" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="9"/><path class="ndl" d="M12 5v14"/></svg><b class="one cf-t1"></b><i class="cf-art"></i></div>
<div class="big">${GUIDE}<div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div>
<div class="ctl"></div>
<svg class="dial-b" viewBox="0 0 40 40" aria-hidden="true"><circle cx="20" cy="20" r="15"/><path class="ndl" d="M20 8v24"/><circle cx="20" cy="20" r="2.2" fill="var(--accent)" stroke="none"/></svg>
<div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div>
<i class="cf-art"></i><div class="one cf-line"></div></div>`;
      const $ = (q) => pod.querySelector(q);
      $('.big').append(app.btn('like', 'cf-btn'));
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'));
      const rail = app.drag($('.cf-rail'));
      const ndls = pod.querySelectorAll('.ndl');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = pod.querySelectorAll('.seek .cf-time');
      root.append(pod);
      let p = '', ang = 0;
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
        },
        frame(a, time, dt) {
          if (reduced.matches || !app.s.playing) return;
          ang = (ang + dt * 24) % 360;
          const d = (ang + a.mid * 20).toFixed(1);
          for (const n of ndls) n.style.transform = `rotate(${d}deg)`;
        },
      };
    },
  });

  // 6. Chasing guide-lights lane: symmetric center-cover header over a recessed seek lane flanked by travelling dots.
  Looks.add('codex', 'island', {
    name: 'Світлова смуга',
    was: 'codex-island-9',
    css: CF.css + `
.pod{position:relative;width:266px;height:42px;border-radius:14px;overflow:hidden;transition:width .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .pod{width:472px;height:176px;border-radius:18px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 7px 3px 11px}
.s-dots{display:flex;gap:3px;flex:none}
.s-dots i{width:4px;height:4px;border-radius:50%;background:var(--accent);opacity:.25}
.small .cf-t1{flex:1}
.small .cf-art{width:28px;height:28px;border-radius:7px;flex:none}
.s-dash{position:absolute;left:12px;right:42px;bottom:4px;height:2px;background:repeating-linear-gradient(90deg,var(--accent) 0 8px,transparent 8px 13px);transform-origin:left;transform:scaleX(var(--p,0))}
.big{padding:12px 15px 11px;display:flex;flex-direction:column;justify-content:space-between}
.hd{display:grid;grid-template-columns:1fr 62px 1fr;align-items:center;gap:12px}
.meta{min-width:0}.meta .cf-big{font-size:15px}.meta .cf-t2{margin-top:2px}
.hd .cf-art{width:62px;height:62px;border-radius:12px;justify-self:center}
.ctl{display:flex;align-items:center;justify-content:flex-end;gap:3px}
.lane{position:relative;height:48px;border-radius:12px;background:rgba(255,255,255,.035);box-shadow:inset 0 0 0 1px rgba(255,255,255,.08);padding:0 14px;display:grid;grid-template-columns:32px 1fr 32px;align-items:center;gap:8px;transform:scaleX(.72);transition:transform .34s var(--out) .06s}
.open .lane{transform:none}
.lane .cf-time:last-child{text-align:right}
.lane .cf-rail::before{mask:repeating-linear-gradient(90deg,#000 0 12px,transparent 12px 16px);-webkit-mask:repeating-linear-gradient(90deg,#000 0 12px,transparent 12px 16px)}
.lights{position:absolute;left:54px;right:54px;display:flex;justify-content:space-between;pointer-events:none}
.lights.t{top:5px}.lights.b{bottom:5px}
.lights i{width:4px;height:2.5px;border-radius:1.5px;background:var(--accent);opacity:.2}
.big .cf-line{text-align:center;padding:0 12px}`,
    mount(root, app) {
      const pod = app.el('div', 'pod cf-solid');
      const lamps = many(16, () => '<i></i>');
      pod.innerHTML = `<div class="small"><span class="s-dots">${many(5, () => '<i></i>')}</span><b class="one cf-t1"></b><i class="cf-art"></i><i class="s-dash"></i></div>
<div class="big"><div class="hd"><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div><i class="cf-art"></i><div class="ctl"></div></div>
<div class="lane"><div class="lights t">${lamps}</div><div class="lights b">${lamps}</div><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div>
<div class="one cf-line"></div></div>`;
      const $ = (q) => pod.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      const rail = app.drag($('.cf-rail')), sDash = $('.s-dash');
      const sDots = pod.querySelectorAll('.s-dots i'), lTop = pod.querySelectorAll('.lights.t i'), lBot = pod.querySelectorAll('.lights.b i');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = pod.querySelectorAll('.lane .cf-time');
      root.append(pod);
      let p = '', tRun = 0;
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); sDash.style.setProperty('--p', k); }
        },
        frame(a, time, dt) {
          if (reduced.matches) return;
          if (app.s.playing) tRun += dt;
          if (!root.classList.contains('open')) {
            sDots.forEach((d, i) => { d.style.opacity = (app.s.playing ? .2 + .8 * Math.pow(.5 + .5 * Math.cos(i * 1.1 - tRun * 5.5), 3) : .22).toFixed(2); });
          } else {
            lTop.forEach((l, i) => {
              const v = (app.s.playing ? .18 + .82 * Math.pow(.5 + .5 * Math.cos(i * .7 - tRun * 6), 3) : .2).toFixed(2);
              l.style.opacity = lBot[i].style.opacity = v;
            });
          }
        },
      };
    },
  });

  // 7. Two-page spread: the left leaf swings open from the centre spine, with a slim accent bookmark on the right.
  Looks.add('codex', 'island', {
    name: 'Розворот',
    was: 'codex-island-10',
    css: CF.css + `
.wrap{position:relative;width:254px;height:42px;perspective:900px;transition:width .36s var(--out),height .36s var(--out)}
.open .wrap{width:458px;height:178px}
.small{position:absolute;inset:0;border-radius:14px;overflow:hidden;display:flex;align-items:center;gap:9px;padding:0 24px 0 6px;transition:opacity .16s,visibility 0s .16s}
.small .cf-art{width:28px;height:28px;border-radius:7px;flex:none}
.small .cf-t1{flex:1}
.s-eq{display:flex;align-items:flex-end;gap:2px;height:12px;flex:none}
.s-eq i{width:2.5px;height:12px;border-radius:1px;background:var(--accent);transform-origin:bottom;transform:scaleY(.28)}
.s-rib{position:absolute;right:10px;top:0;width:5px;height:24px;border-radius:0 0 2px 2px;background:var(--accent)}
.open .small{opacity:0;visibility:hidden}
.big{position:absolute;inset:0;opacity:0;visibility:hidden;transition:opacity .18s,visibility 0s .18s}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .05s,visibility 0s}
.leaf{position:absolute;top:0;bottom:0;overflow:hidden}
.left{left:0;width:184px;border-radius:18px 5px 5px 18px;transform-origin:100% 50%;transform:rotateY(105deg);transition:transform .44s var(--out);padding:16px 14px 14px;display:flex;flex-direction:column;align-items:center;justify-content:space-between}
.open .left{transform:none}
.left .cf-art{width:108px;height:108px;border-radius:14px}
.seek{width:100%;display:grid;grid-template-columns:28px 1fr 28px;align-items:center;gap:5px}
.seek .cf-time:last-child{text-align:right}
.right{right:0;width:271px;border-radius:5px 18px 18px 5px;padding:16px 18px 14px;display:flex;flex-direction:column;justify-content:space-between}
.rib{position:absolute;right:18px;top:0;width:6px;height:36px;border-radius:0 0 3px 3px;background:var(--accent);transform-origin:50% 0}
.meta{padding-right:18px}.meta .cf-big{font-size:16px}.meta .cf-t2{margin-top:3px}
.ctl{display:flex;align-items:center;gap:6px}.ctl .like{margin-left:auto}
.ly{padding-top:10px;border-top:1px solid rgba(255,255,255,.08)}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="small cf-solid"><i class="cf-art"></i><b class="one cf-t1"></b><span class="s-eq"><i></i><i></i><i></i></span><i class="s-rib"></i></div>
<div class="big"><div class="leaf left cf-solid"><i class="cf-art"></i><div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div></div>
<div class="leaf right cf-solid"><i class="rib"></i><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div><div class="ctl"></div><div class="ly"><div class="one cf-line"></div></div></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      const rail = app.drag($('.cf-rail')), rib = $('.rib');
      const sEq = wrap.querySelectorAll('.s-eq i');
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
          if (reduced.matches) return;
          const on = app.s.playing;
          if (!root.classList.contains('open')) {
            sEq.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .25 + .75 * clamp(a.bands[2 + i * 7] * 1.2, 0, 1) : .25).toFixed(2)})`; });
          } else {
            rib.style.transform = `scaleY(${(on ? 1 + a.pulse * .12 : 1).toFixed(3)})`;
          }
        },
      };
    },
  });

  // 8. Framed spectrum panel: blinking accent caret after the title and a wide segmented block-spectrum meter.
  Looks.add('codex', 'island', {
    name: 'Рядок спектру',
    was: 'codex-s2-island-1',
    css: CF.css + `
.pod{position:relative;width:258px;height:42px;border-radius:14px;overflow:hidden;transition:width .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .pod{width:436px;height:172px;border-radius:18px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:8px;padding:0 11px 0 7px}
.small .cf-art{width:28px;height:28px;border-radius:7px;flex:none}
.s-tit{flex:1;min-width:0;display:flex;align-items:center;gap:4px}
.caret{width:2px;height:13px;border-radius:1px;background:var(--accent);flex:none;animation:blink 1.1s steps(2,end) infinite}
.paused .caret{animation:none;opacity:.3}
@keyframes blink{50%{opacity:.15}}
.meter{display:flex;align-items:flex-end;gap:2px;mask:repeating-linear-gradient(0deg,#000 0 3px,transparent 3px 4.5px);-webkit-mask:repeating-linear-gradient(0deg,#000 0 3px,transparent 3px 4.5px)}
.meter i{flex:1;height:100%;background:var(--accent);transform-origin:bottom;transform:scaleY(.15)}
.small .meter{width:38px;height:18px;flex:none}
.big{padding:9px}
.frame{width:100%;height:100%;border-radius:12px;border:1px solid rgba(255,255,255,.09);padding:11px 13px 10px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;gap:12px;min-width:0}
.top .cf-art{width:76px;height:76px;border-radius:10px;flex:none}
.rt{flex:1;min-width:0;display:flex;flex-direction:column;justify-content:space-between}
.t-row{display:flex;align-items:center;gap:6px;min-width:0}
.t-row .cf-big{font-size:15.5px}
.rt .meter{height:26px;width:100%;margin-top:4px}
.mid{display:flex;align-items:center;gap:6px}
.ctl{display:flex;align-items:center;gap:3px;flex:none}
.seek{flex:1;display:grid;grid-template-columns:28px 1fr 28px;align-items:center;gap:6px;margin:0 2px}
.seek .cf-time:last-child{text-align:right}
.frame .cf-line{text-align:center}`,
    mount(root, app) {
      const pod = app.el('div', 'pod cf-solid');
      pod.innerHTML = `<div class="small"><i class="cf-art"></i><div class="s-tit"><b class="one cf-t1"></b><i class="caret"></i></div><div class="meter s-m">${many(6, () => '<i></i>')}</div></div>
<div class="big"><div class="frame"><div class="top"><i class="cf-art"></i><div class="rt"><div class="t-row"><div class="one cf-big"></div><i class="caret"></i></div><div class="one cf-t2"></div><div class="meter b-m">${many(24, () => '<i></i>')}</div></div></div>
<div class="mid"><div class="ctl"></div><div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div></div>
<div class="one cf-line"></div></div></div>`;
      const $ = (q) => pod.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'));
      $('.mid').append(app.btn('like', 'cf-btn'));
      const rail = app.drag($('.cf-rail'));
      const sM = pod.querySelectorAll('.s-m i'), bM = pod.querySelectorAll('.b-m i');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = pod.querySelectorAll('.seek .cf-time');
      root.append(pod);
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
            sM.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .12 + .88 * clamp(a.bands[i * 5 + 1] * 1.4, 0, 1) : .12).toFixed(2)})`; });
          } else {
            bM.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .1 + .9 * clamp(a.bands[(i * 4) % 31] * 1.35, 0, 1) : .1).toFixed(2)})`; });
          }
        },
      };
    },
  });
})();
