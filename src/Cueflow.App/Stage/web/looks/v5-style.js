'use strict';
// Version 5: the picked looks redrawn in Cueflow's own style. What every one of them shares: the player's colours, type,
// buttons, sliders and surfaces, taken from the app itself (Stage/web/stage.css and the WPF island). A look puts CF.css
// before its own css and uses the cf- classes; no textures, no other colours than the song's accent.

const CF = (() => {
  const css = `
:host{--text:#f7f7fa;--muted:#b9b9c4;--edge:rgba(255,255,255,.13);--out:cubic-bezier(.22,.8,.24,1);
  --shadow:0 18px 42px rgba(0,0,0,.42),0 3px 9px rgba(0,0,0,.26)}
.cf-solid{background:rgb(23 22 27/.96);box-shadow:inset 0 0 0 1px var(--edge),inset 0 1px 0 rgba(255,255,255,.07),var(--shadow)}
.cf-glass{background:rgb(15 15 20/.64);-webkit-backdrop-filter:blur(22px) saturate(1.3);backdrop-filter:blur(22px) saturate(1.3);
  box-shadow:inset 0 0 0 1px var(--edge),inset 0 1px 1px rgba(255,255,255,.16),var(--shadow)}
.cf-btn{width:30px;height:30px;border-radius:50%;color:#dedee6;transition:background-color .14s,color .14s,scale .1s}
.cf-btn:hover{background:rgba(255,255,255,.1);color:#fff}.cf-btn:active{scale:.93}.cf-btn:hover svg.i{scale:1}
.cf-main{width:34px;height:34px;background:rgba(255,255,255,.15);color:#fff}.cf-main:hover{background:rgba(255,255,255,.24)}.cf-main svg.i{width:18px;height:18px}
.liked .cf-btn.like{color:var(--accent)}
.cf-rail{position:relative;height:18px;--p:0}
.cf-rail::before{content:"";position:absolute;left:0;right:0;top:50%;height:3px;margin-top:-1.5px;border-radius:2px;
  background:linear-gradient(90deg,var(--fill,var(--accent)) calc(var(--p)*100%),rgba(255,255,255,.22) 0)}
.cf-rail::after{content:"";position:absolute;top:50%;left:calc(var(--p)*100%);width:11px;height:11px;margin:-5.5px 0 0 -5.5px;border-radius:50%;
  background:#fff;box-shadow:0 1px 5px rgba(0,0,0,.45);opacity:0;transition:opacity .12s}
.cf-rail:is(:hover,:focus-visible)::after{opacity:1}.cf-rail:focus-visible{outline-offset:3px;border-radius:9px}
.cf-rail.vol{--fill:#dcdce4}
.cf-t1{font-size:12.5px;font-weight:600;line-height:17px;color:var(--text)}
.cf-t2{font-size:11px;line-height:14px;color:var(--muted)}
.cf-big{font:600 17px/1.2 "Segoe UI Variable Display","Segoe UI",system-ui,sans-serif;letter-spacing:-.01em}
.cf-time{font-size:10px;line-height:14px;color:var(--muted);font-variant-numeric:tabular-nums}
.cf-line{font-size:12px;line-height:16px;color:#e4e4ea}
.cf-src{font-size:11px;font-weight:600;color:var(--muted)}
.cf-art{background:#26262e var(--art) center/cover;border-radius:9px;box-shadow:inset 0 0 0 1px rgba(255,255,255,.12)}
.cf-cover{background:#1b1b22 var(--art) center/cover;border-radius:16px;
  box-shadow:inset 0 0 0 1px rgba(255,255,255,.2),inset 0 1px 0 rgba(255,255,255,.22),0 22px 54px rgba(0,0,0,.46),0 4px 14px rgba(0,0,0,.3)}
@media (prefers-reduced-motion:reduce){*{transition:none!important;animation:none!important}}
`;

  // The carousel's covers as the app draws them; a look adds its own motion to this.
  const carousel = `
.cover{border-radius:16px;box-shadow:0 22px 54px rgba(0,0,0,.46),0 4px 14px rgba(0,0,0,.3)}
.cover::after{content:"";position:absolute;inset:0;border-radius:inherit;pointer-events:none;box-shadow:inset 0 0 0 1px rgba(255,255,255,.2),inset 0 1px 0 rgba(255,255,255,.22)}
.cap{margin-top:12px}.cap b{font-size:13px;font-weight:600}.cap span{font-size:11.5px;color:var(--muted)}`;

  // A soft round light for the music scenes: a gradient, never shadowBlur.
  function glow(g, x, y, r, color, alpha = 1) {
    if (r <= 0 || alpha <= 0) return;
    const k = g.createRadialGradient(x, y, 0, x, y, r);
    k.addColorStop(0, color);
    k.addColorStop(1, 'rgba(0,0,0,0)');
    g.globalAlpha = alpha;
    g.fillStyle = k;
    g.fillRect(x - r, y - r, r * 2, r * 2);
    g.globalAlpha = 1;
  }

  // Where a look came from: looks of version 5 say `was: 'claude-island-2'`.
  return { css, carousel, glow };
})();
