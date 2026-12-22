'use strict';
// The lyric style "By hand": each line is written with a pen while it is sung. Strokes come from Tegaki (hand-letters.js),
// loaded the first time the style is used. A line with a letter the hand does not know (Korean, emoji) stays plain text.
const Hand = (() => {
  const NS = 'http://www.w3.org/2000/svg', UP = 900, DOWN = 320;
  let all = null, asked = false;
  function letters(set) {
    all = set;
    lineShown = null; // the line on screen is written anew
    if (typeof tick === 'function') tick();
  }
  function can(text) {
    if (!all) {
      if (!asked) { asked = true; const s = el('script'); s.src = 'hand-letters.js'; document.head.append(s); }
      return false;
    }
    return [...text.normalize('NFC')].every((c) => c === ' ' || c === '\u00a0' || all[c]);
  }
  const node = (name, set) => { const n = document.createElementNS(NS, name); for (const k in set) n.setAttribute(k, set[k]); return n; };
  // len: how long the whole line is written, gone: how much of it has already been sung (ms).
  function write(text, len, gone) {
    const words = text.normalize('NFC').split(/[ \u00a0]+/).filter(Boolean);
    const time = (c) => { const s = all[c][1].at(-1); return s ? s[0] + s[1] + 60 : 60; };
    const total = words.reduce((sum, w) => sum + [...w].reduce((a, c) => a + time(c), 90), 0) || 1, k = len / total;
    let at = 0;
    return words.flatMap((w, i) => {
      const box = el('span', 'hw'), said = el('span', 'said', w), g = [];
      let x = 0;
      for (const c of w) {
        const [adv, strokes] = all[c];
        for (const [start, dur, width, points] of strokes) {
          const p = node('path', { d: 'M' + points, 'stroke-width': width, transform: `translate(${x} 0)`, pathLength: 1 });
          p.style.animationDelay = `${((at + start) * k - gone).toFixed(0)}ms`;
          p.style.animationDuration = `${Math.max(40, dur * k).toFixed(0)}ms`;
          g.push(p);
        }
        x += adv;
        at += time(c);
      }
      at += 90;
      const svg = node('svg', { viewBox: `-40 ${-UP} ${x + 80} ${UP + DOWN}`, 'aria-hidden': 'true' });
      svg.style.width = `${((x + 80) / (UP + DOWN)).toFixed(3)}em`;
      svg.append(...g);
      box.append(svg, said);
      return i ? [' ', box] : [box];
    });
  }
  return { letters, can, write };
})();
