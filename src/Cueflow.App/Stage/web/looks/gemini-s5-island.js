'use strict';
// Version 5: the picked looks in Cueflow's own style (see CONTRACT.md, "Version 5"). Same order as looks/v5-order.txt.
(() => {
  const text = (n, v) => { if (n.textContent !== v) n.textContent = v; };
  const prog = (s) => (s.dur ? clamp(s.pos / s.dur, 0, 1) : 0);
  const NS = 'http://www.w3.org/2000/svg';
  const svgEl = (tag, attrs, parent) => {
    const n = document.createElementNS(NS, tag);
    for (const k in attrs) n.setAttribute(k, attrs[k]);
    if (parent) parent.append(n);
    return n;
  };
  const WAVE = Array.from({ length: 50 }, (_, i) => .28 + .72 * Math.abs(Math.sin(i * .53 + .7) * Math.cos(i * .19 - .4) + .25 * Math.sin(i * 1.3)));
  const PINS = [.16, .39, .63, .84];

  // 1. Anchored top slot with a moving progress cursor; the slim ribbon unfurls downward into a clean sheet.
  Looks.add('gemini', 'island', {
    name: 'Розгорнута стрічка',
    was: 'gemini-island-5',
    css: CF.css + `
.wrap{position:relative;width:268px;height:42px;transition:width .36s var(--out),height .38s var(--out)}
.open .wrap{width:460px;height:178px}
.head{position:absolute;left:22px;right:22px;top:0;height:10px;border-radius:5px;z-index:5;transition:left .36s var(--out),right .36s var(--out)}
.open .head{left:8px;right:8px}
.slot{position:absolute;left:10px;right:10px;top:3px;height:4px;border-radius:2px;background:rgba(255,255,255,.12);overflow:hidden}
.stylus{position:absolute;top:0;bottom:0;left:calc(var(--p,0)*(100% - 14px));width:14px;border-radius:2px;background:var(--accent)}
.small,.sheet{position:absolute;left:16px;right:16px;top:8px;transition:opacity .18s,transform .34s var(--out),visibility 0s .18s}
.small{height:34px;border-radius:4px 4px 14px 14px;display:flex;align-items:center;gap:9px;padding:0 12px 0 11px;overflow:hidden}
.small::before,.sheet::before{content:"";position:absolute;left:0;top:0;bottom:0;width:3px;background:var(--accent)}
.small .cf-art{width:22px;height:22px;border-radius:6px;flex:none}
.small .cf-t1{flex:1}
.eq{display:flex;align-items:flex-end;gap:2px;height:12px;flex:none}
.eq i{width:2.5px;height:12px;border-radius:1px;background:var(--accent);transform-origin:bottom;transform:scaleY(.28)}
.open .small{opacity:0;visibility:hidden;transform:translateY(4px)}
.sheet{bottom:0;border-radius:4px 4px 18px 18px;overflow:hidden;opacity:0;visibility:hidden;transform:translateY(-12px);padding:14px 18px 12px 20px;display:flex;flex-direction:column;justify-content:space-between}
.open .sheet{opacity:1;visibility:visible;transform:none;transition:opacity .22s .06s,transform .36s var(--out) .04s,visibility 0s}
.st1,.st2,.st3{opacity:0;transform:translateY(-6px);transition:opacity .22s,transform .3s var(--out)}
.open .st1{opacity:1;transform:none;transition-delay:.08s}
.open .st2{opacity:1;transform:none;transition-delay:.14s}
.open .st3{opacity:1;transform:none;transition-delay:.2s}
.top{display:flex;align-items:center;gap:12px;min-width:0;padding-bottom:10px;border-bottom:1px solid rgba(255,255,255,.08)}
.top .cf-art{width:56px;height:56px;border-radius:10px;flex:none}
.meta{flex:1;min-width:0;display:flex;flex-direction:column;gap:2px}
.meta .cf-big{font-size:16px}
.meta .cf-line{margin-top:3px;padding-left:8px;border-left:2px solid var(--accent)}
.meta .cf-line.empty{border-left-color:transparent;padding-left:0}
.seek{display:grid;grid-template-columns:30px 1fr 30px;align-items:center;gap:8px}
.seek .cf-time:last-child{text-align:right}
.ctl{display:flex;align-items:center;justify-content:space-between}
.mid{display:flex;align-items:center;gap:6px}`,
    mount(root, app) {
      const wrap = app.el('div', 'wrap');
      wrap.innerHTML = `<div class="head cf-solid"><div class="slot"><i class="stylus"></i></div></div>
<div class="small cf-solid"><i class="cf-art"></i><b class="one cf-t1"></b><span class="eq"><i></i><i></i><i></i><i></i></span></div>
<div class="sheet cf-solid"><div class="top st1"><i class="cf-art"></i><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div></div>
<div class="seek st2"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div>
<div class="ctl st3"><div class="mid"></div></div></div>`;
      const $ = (q) => wrap.querySelector(q);
      $('.mid').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'));
      $('.ctl').append(app.btn('like', 'cf-btn'));
      const rail = app.drag($('.cf-rail')), stylus = $('.stylus'), eq = wrap.querySelectorAll('.eq i');
      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, dur] = wrap.querySelectorAll('.seek .cf-time');
      root.append(wrap);
      let p = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist);
          const ln = s.line || '';
          text(line, ln);
          line.classList.toggle('empty', !ln);
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); stylus.style.setProperty('--p', k); }
        },
        frame(a) {
          if (reduced.matches || root.classList.contains('open')) return;
          const on = app.s.playing;
          eq.forEach((b, i) => { b.style.transform = `scaleY(${(on ? .22 + .78 * clamp(a.bands[i * 5 + 2] * 1.15, 0, 1) : .22).toFixed(2)})`; });
        },
      };
    },
  });

  // 2. Calm top-edge sheet with concave ears; the played portion of the seek bar is a living wave, the rest stays straight.
  Looks.add('gemini', 'island', {
    name: 'Хвиляста смужка',
    was: 'gemini-s2-island-2',
    css: CF.css + `
.sheet{position:relative;margin-top:-8px;width:274px;height:40px;transition:width .36s var(--out),height .36s var(--out)}
.open .sheet{width:470px;height:178px}
.ear{position:absolute;top:0;width:12px;height:12px;pointer-events:none}
.ear.l{left:0;background:radial-gradient(circle at 0 100%,transparent 11.5px,rgb(23 22 27/.96) 12px)}
.ear.r{right:0;background:radial-gradient(circle at 100% 100%,transparent 11.5px,rgb(23 22 27/.96) 12px)}
.hull{position:absolute;inset:0 12px;border-radius:0 0 18px 18px;overflow:hidden;transition:border-radius .36s var(--out)}
.open .hull{border-radius:0 0 24px 24px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 11px 6px 13px}
.small .cf-t1{flex:1}
.small .cf-art{width:22px;height:22px;border-radius:6px;flex:none}
.c-wave{position:absolute;left:12px;right:12px;bottom:2px;height:9px;pointer-events:none}
.big{padding:14px 16px 12px;display:flex;flex-direction:column;justify-content:space-between}
.upper{display:grid;grid-template-columns:1fr 74px;gap:14px;align-items:center}
.meta{min-width:0;display:flex;flex-direction:column;gap:2px}
.meta .cf-big{font-size:16px}.meta .cf-line{margin-top:4px}
.pocket{position:relative;width:74px;height:74px}
.pocket .cf-art{display:block;width:100%;height:100%;border-radius:12px}
.pocket .like{position:absolute;left:-10px;bottom:-8px;width:28px;height:28px;background:rgb(23 22 27/.96);box-shadow:inset 0 0 0 1px var(--edge)}
.pocket .like:hover{background:#2a2931}
.wave-bar{position:relative;height:28px;display:flex;align-items:center}
.wave-svg{width:100%;height:28px;display:block;overflow:visible}
.node{transition:r .14s}.wave-bar:is(:hover,:focus-visible) .node{r:5.8}
.bot{display:flex;align-items:center;justify-content:space-between;gap:10px}
.ctl{display:flex;align-items:center;gap:4px}
.tms{display:flex;align-items:center;gap:5px}
.tms b{color:var(--text);font-weight:600}`,
    mount(root, app) {
      const sheet = app.el('div', 'sheet');
      sheet.innerHTML = `<i class="ear l"></i><i class="ear r"></i><div class="hull cf-solid">
<div class="small"><b class="one cf-t1"></b><i class="cf-art"></i></div>
<div class="big"><div class="upper"><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div><div class="one cf-line"></div></div><div class="pocket"><i class="cf-art"></i></div></div>
<div class="wave-bar"></div>
<div class="bot"><div class="ctl"></div><div class="tms cf-time"><b></b><span>/</span><span></span></div></div></div></div>`;
      const $ = (q) => sheet.querySelector(q);
      $('.pocket').append(app.btn('like', 'cf-btn'));
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'));

      const cw = svgEl('svg', { class: 'c-wave', viewBox: '0 0 226 9', preserveAspectRatio: 'none', 'aria-hidden': 'true' }, $('.small'));
      const cwLive = svgEl('path', { fill: 'none', stroke: 'var(--accent)', 'stroke-width': '1.8', 'stroke-linecap': 'round' }, cw);
      const cwFlat = svgEl('line', { y1: '4.5', y2: '4.5', stroke: 'rgba(255,255,255,.22)', 'stroke-width': '1.4' }, cw);

      const wb = app.drag($('.wave-bar'));
      const ws = svgEl('svg', { class: 'wave-svg', viewBox: '0 0 414 28', 'aria-hidden': 'true' }, wb);
      const wEcho = svgEl('path', { fill: 'none', stroke: 'var(--accent)', 'stroke-width': '1.3', opacity: '.28', 'stroke-linecap': 'round' }, ws);
      const wMain = svgEl('path', { fill: 'none', stroke: 'var(--accent)', 'stroke-width': '2.4', 'stroke-linecap': 'round' }, ws);
      const wFlat = svgEl('line', { y1: '14', y2: '14', stroke: 'rgba(255,255,255,.22)', 'stroke-width': '2', 'stroke-linecap': 'round' }, ws);
      const wNode = svgEl('circle', { class: 'node', cy: '14', r: '4.5', fill: '#fff', stroke: 'var(--accent)', 'stroke-width': '2' }, ws);

      const [sm, big, artist, line] = [$('.small b'), $('.cf-big'), $('.cf-t2'), $('.cf-line')];
      const [pos, , dur] = sheet.querySelectorAll('.tms>*');
      root.append(sheet);

      const draw = (a, time) => {
        const p = prog(app.s);
        const on = app.s.playing && !reduced.matches;
        const amp = on ? 2 + a.bass * 5.4 + a.mid * 2.8 : .5;
        if (!root.classList.contains('open')) {
          const xe = 2 + p * 222;
          let d = 'M2 4.5';
          for (let x = 2; x <= xe; x += 6) {
            const e = Math.sin(((x - 2) / Math.max(8, xe - 2)) * Math.PI);
            d += `L${x.toFixed(1)} ${(4.5 + Math.sin(x * .2 - time * 6.5) * amp * .36 * e).toFixed(1)}`;
          }
          d += `L${xe.toFixed(1)} 4.5`;
          cwLive.setAttribute('d', d);
          cwFlat.setAttribute('x1', xe.toFixed(1));
          cwFlat.setAttribute('x2', '224');
        } else {
          const xe = 4 + p * 406;
          let dm = 'M4 14', de = 'M4 14';
          for (let x = 4; x <= xe; x += 6) {
            const u = (x - 4) / Math.max(10, xe - 4);
            const e = Math.pow(Math.sin(u * Math.PI), .75);
            const w1 = Math.sin(x * .11 - time * 7) * amp + Math.sin(x * .22 + time * 4) * amp * .35;
            const w2 = Math.sin(x * .09 - time * 5 + 1.2) * amp * .72;
            dm += `L${x.toFixed(1)} ${(14 + w1 * e).toFixed(1)}`;
            de += `L${x.toFixed(1)} ${(14 + w2 * e).toFixed(1)}`;
          }
          dm += `L${xe.toFixed(1)} 14`;
          de += `L${xe.toFixed(1)} 14`;
          wMain.setAttribute('d', dm);
          wEcho.setAttribute('d', de);
          wFlat.setAttribute('x1', xe.toFixed(1));
          wFlat.setAttribute('x2', '410');
          wNode.setAttribute('cx', xe.toFixed(1));
        }
      };

      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist); text(line, s.line || '');
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          draw(app.a, 0);
        },
        frame(a, time) { draw(a, time); },
      };
    },
  });

  // 3. Tall mirrored waveform across the song with minimal circular marker pins that pop up as the playhead reaches them.
  Looks.add('gemini', 'island', {
    name: 'Хвиля з мітками',
    was: 'gemini-s2-island-9',
    css: CF.css + `
.deck{position:relative;width:276px;height:42px;border-radius:14px;overflow:hidden;transition:width .34s var(--out),height .34s var(--out),border-radius .34s var(--out)}
.open .deck{width:474px;height:182px;border-radius:18px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:9px;padding:0 11px 0 6px}
.small .cf-art{width:30px;height:30px;border-radius:8px;flex:none}
.c-col{flex:1;min-width:0;display:flex;flex-direction:column;gap:3px}
.c-bars{height:10px;display:flex;align-items:flex-end;gap:1.5px}
.c-bars i{flex:1;border-radius:1px;background:rgba(255,255,255,.22)}
.c-bars i.on{background:var(--accent)}
.big{padding:11px 14px 10px;display:flex;flex-direction:column;justify-content:space-between}
.top{display:flex;align-items:center;gap:10px;min-width:0}
.ctl{display:flex;align-items:center;gap:3px;flex:none}
.meta{flex:1;min-width:0}
.meta .cf-t1{font-size:14px}.meta .cf-t2{margin-top:1px}
.top .cf-art{width:44px;height:44px;border-radius:10px;flex:none}
.wf{position:relative;height:78px;padding-top:14px}
.wf-bars{position:relative;width:100%;height:62px;display:flex;align-items:stretch;gap:2px}
.col{flex:1;display:flex;flex-direction:column;pointer-events:none}
.u{height:42px;display:flex;align-items:flex-end}
.u i{width:100%;border-radius:1.5px 1.5px 0 0;background:rgba(255,255,255,.24);transform-origin:bottom}
.d{height:18px;margin-top:2px;display:flex;align-items:flex-start}
.d i{width:100%;border-radius:0 0 1.5px 1.5px;background:rgba(255,255,255,.09)}
.col.on .u i{background:var(--accent)}
.col.on .d i{background:color-mix(in srgb,var(--accent) 36%,transparent)}
.pin{position:absolute;top:4px;width:12px;height:12px;margin-left:-6px;border-radius:50%;background:rgb(23 22 27/.96);box-shadow:inset 0 0 0 1.5px rgba(255,255,255,.4);z-index:3;pointer-events:none;transition:transform .22s var(--out)}
.pin::before{content:"";position:absolute;inset:3px;border-radius:50%;background:rgba(255,255,255,.4);transition:background-color .18s}
.pin::after{content:"";position:absolute;left:5.5px;top:12px;width:1px;height:42px;background:rgba(255,255,255,.16)}
.pin.pop{transform:translateY(-2px) scale(1.25);box-shadow:inset 0 0 0 1.5px var(--accent)}
.pin.pop::before{background:var(--accent)}
.pin.pop::after{background:var(--accent);opacity:.65}
.wt{position:absolute;top:50px;padding:1px 5px;border-radius:4px;background:rgb(23 22 27/.92);z-index:4;pointer-events:none}
.wt.l{left:0;color:var(--text)}.wt.r{right:0}
.strip{display:flex;align-items:center;gap:8px;padding:5px 10px;border-radius:10px;background:rgba(255,255,255,.04);box-shadow:inset 0 0 0 1px rgba(255,255,255,.06)}
.strip i{width:6px;height:6px;border-radius:50%;background:var(--accent);flex:none}
.strip .cf-line{flex:1}`,
    mount(root, app) {
      const deck = app.el('div', 'deck cf-solid');
      const miniHtml = Array.from({ length: 24 }, (_, i) => `<i style="height:${Math.max(2, Math.round(WAVE[i * 2] * 10))}px"></i>`).join('');
      const colsHtml = WAVE.map((h) => `<div class="col"><div class="u"><i style="height:${Math.round(h * 40)}px"></i></div><div class="d"><i style="height:${Math.round(h * 16)}px"></i></div></div>`).join('');
      const pinsHtml = PINS.map((at) => `<i class="pin" style="left:${(at * 100).toFixed(0)}%"></i>`).join('');
      deck.innerHTML = `<div class="small"><i class="cf-art"></i><div class="c-col"><b class="one cf-t1"></b><div class="c-bars">${miniHtml}</div></div></div>
<div class="big"><div class="top"><div class="ctl"></div><div class="meta"><div class="one cf-t1"></div><div class="one cf-t2"></div></div><i class="cf-art"></i></div>
<div class="wf"><div class="wf-bars">${colsHtml}</div>${pinsHtml}<span class="wt l cf-time"></span><span class="wt r cf-time"></span></div>
<div class="strip"><i></i><div class="one cf-line"></div></div></div>`;
      const $ = (q) => deck.querySelector(q);
      $('.ctl').append(app.btn('play', 'cf-btn cf-main'), app.btn('prev', 'cf-btn'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      app.drag($('.wf'));
      const miniB = deck.querySelectorAll('.c-bars i');
      const cols = [...deck.querySelectorAll('.col')].map((c) => ({ c, u: c.querySelector('.u i') }));
      const pins = [...deck.querySelectorAll('.pin')].map((el, i) => ({ el, at: PINS[i] }));
      const [sm, big, artist, line] = [$('.small b'), $('.meta .cf-t1'), $('.meta .cf-t2'), $('.strip .cf-line')];
      const [pos, dur] = deck.querySelectorAll('.wt');
      const strip = $('.strip');
      root.append(deck);
      let cutM = -1, cutC = -1, lastIdx = -1;
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist);
          const ln = s.line || '';
          text(line, ln);
          strip.style.opacity = ln ? '1' : '0';
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const p = prog(s);
          const nm = Math.round(p * miniB.length);
          if (nm !== cutM) { cutM = nm; miniB.forEach((b, i) => b.classList.toggle('on', i < nm)); }
          const nc = Math.round(p * cols.length);
          if (nc !== cutC) {
            cutC = nc;
            cols.forEach((col, i) => col.c.classList.toggle('on', i < nc));
            let best = 0, bestD = 9;
            pins.forEach((pin, idx) => { const d = Math.abs(p - pin.at); if (d < bestD) { bestD = d; best = idx; } });
            pins.forEach((pin, idx) => pin.el.classList.toggle('pop', idx === best || Math.abs(p - pin.at) < .08));
          }
        },
        frame(a) {
          if (!app.s.playing || reduced.matches || !root.classList.contains('open')) return;
          const cur = Math.floor(clamp(prog(app.s), 0, .999) * cols.length);
          if (lastIdx !== -1 && lastIdx !== cur) {
            for (let j = -3; j <= 3; j++) {
              const k = lastIdx + j;
              if (k >= 0 && k < cols.length) cols[k].u.style.transform = '';
            }
          }
          lastIdx = cur;
          for (let j = -3; j <= 3; j++) {
            const k = cur + j;
            if (k >= 0 && k < cols.length) {
              const boost = 1 + (1 - Math.abs(j) / 4) * a.pulse * .18;
              cols[k].u.style.transform = `scaleY(${boost.toFixed(2)})`;
            }
          }
        },
      };
    },
  });

  // 4. Top-edge notch with a live word-by-word lyric ticker when closed and a 3-line lyric roller on the right when open.
  Looks.add('gemini', 'island', {
    name: 'Караоке-рядок',
    was: 'gemini-s3-island-10',
    css: CF.css + `
.notch{position:relative;margin-top:-8px;width:280px;height:40px;transition:width .36s var(--out),height .38s var(--out)}
.open .notch{width:476px;height:178px}
.ear{position:absolute;top:0;width:12px;height:12px;pointer-events:none}
.ear.l{left:0;background:radial-gradient(circle at 0 100%,transparent 11.5px,rgb(23 22 27/.96) 12px)}
.ear.r{right:0;background:radial-gradient(circle at 100% 100%,transparent 11.5px,rgb(23 22 27/.96) 12px)}
.body{position:absolute;inset:0 12px;border-radius:0 0 20px 20px;overflow:hidden;transition:border-radius .36s var(--out)}
.open .body{border-radius:0 0 24px 24px}
.small,.big{position:absolute;inset:0;transition:opacity .18s,visibility 0s .18s}
.big{opacity:0;visibility:hidden}.open .small{opacity:0;visibility:hidden}
.open .big{opacity:1;visibility:visible;transition:opacity .22s .08s,visibility 0s}
.small{display:flex;align-items:center;gap:8px;padding:2px 11px 4px 9px}
.small .cf-art{width:24px;height:24px;border-radius:6px;flex:none}
.small .cf-t1{max-width:86px;flex:none}
.sep{width:1px;height:14px;background:rgba(255,255,255,.16);flex:none}
.tick{flex:1;min-width:0;font-size:11.5px;line-height:15px;color:#7f7f8c}
.tick b{color:var(--text);font-weight:600}
.pdot{width:5px;height:5px;border-radius:50%;background:var(--accent);flex:none}
.paused .pdot{opacity:.28}
.big{padding:14px 15px 13px;display:grid;grid-template-columns:1fr 174px;gap:12px}
.left{min-width:0;display:flex;flex-direction:column;justify-content:space-between}
.hd{display:flex;align-items:center;gap:10px;min-width:0}
.hd .cf-art{width:54px;height:54px;border-radius:11px;flex:none}
.meta{flex:1;min-width:0}.meta .cf-big{font-size:15.5px}.meta .cf-t2{margin-top:2px}
.ctl{display:flex;align-items:center;gap:4px}
.seek{display:grid;grid-template-columns:30px 1fr 30px;align-items:center;gap:6px}
.seek .cf-time:last-child{text-align:right}
.roller{border-radius:14px;padding:10px;background:rgba(255,255,255,.035);box-shadow:inset 0 0 0 1px rgba(255,255,255,.07);display:flex;flex-direction:column;justify-content:center;gap:8px;overflow:hidden}
.rl{font-size:11px;line-height:15px;color:#6c6c78}
.rl.cur{font-size:12.5px;font-weight:600;line-height:17px;color:var(--text);padding:5px 8px;border-radius:8px;background:rgba(255,255,255,.06);border-left:2.5px solid var(--accent);white-space:normal;display:-webkit-box;-webkit-line-clamp:2;-webkit-box-orient:vertical;overflow:hidden}
.rl.nxt{color:#9a9aa8}`,
    mount(root, app) {
      const notch = app.el('div', 'notch');
      notch.innerHTML = `<i class="ear l"></i><i class="ear r"></i><div class="body cf-solid">
<div class="small"><i class="cf-art"></i><b class="one cf-t1"></b><i class="sep"></i><div class="tick one"><b></b><span></span></div><i class="pdot"></i></div>
<div class="big"><div class="left"><div class="hd"><i class="cf-art"></i><div class="meta"><div class="one cf-big"></div><div class="one cf-t2"></div></div></div>
<div class="ctl"></div><div class="seek"><span class="cf-time"></span><div class="cf-rail"></div><span class="cf-time"></span></div></div>
<div class="roller"><div class="rl prev one"></div><div class="rl cur"></div><div class="rl nxt one"></div></div></div></div>`;
      const $ = (q) => notch.querySelector(q);
      $('.ctl').append(app.btn('prev', 'cf-btn'), app.btn('play', 'cf-btn cf-main'), app.btn('next', 'cf-btn'), app.btn('like', 'cf-btn'));
      const rail = app.drag($('.cf-rail'));
      const [sm, big, artist] = [$('.small b'), $('.cf-big'), $('.cf-t2')];
      const [cHi, cRest] = [$('.tick b'), $('.tick span')];
      const [rPrev, rCur, rNxt] = [$('.rl.prev'), $('.rl.cur'), $('.rl.nxt')];
      const [pos, dur] = notch.querySelectorAll('.seek .cf-time');
      const pdot = $('.pdot');
      root.append(notch);
      let p = '', lastLine = '', prevLine = '';
      return {
        state(s, t) {
          text(sm, t.title); text(big, t.title); text(artist, t.artist);
          text(pos, app.fmt(s.pos)); text(dur, app.fmt(s.dur));
          const k = prog(s).toFixed(3);
          if (k !== p) { p = k; rail.style.setProperty('--p', k); }
          const ln = s.line || '';
          if (ln !== lastLine) {
            if (lastLine) prevLine = lastLine;
            lastLine = ln;
          }
          const words = ln.split(/\s+/).filter(Boolean);
          const idx = words.length ? Math.min(words.length, Math.floor(((s.pos % 5) / 4.4) * words.length) + 1) : 0;
          text(cHi, words.slice(0, idx).join(' ') + (idx && idx < words.length ? ' ' : ''));
          text(cRest, words.slice(idx).join(' '));
          text(rPrev, prevLine || (s.nextLine ? '· · ·' : ''));
          text(rCur, ln || '\u00A0');
          text(rNxt, s.nextLine || '');
        },
        frame(a) {
          if (root.classList.contains('open')) return;
          pdot.style.opacity = (app.s.playing ? .4 + a.pulse * .6 : .28).toFixed(2);
        },
      };
    },
  });
})();
