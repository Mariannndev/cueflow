'use strict';
// A small level meter in block characters for "Loading" rows: a frame depends only on t,
// it plays only while it can be seen, and holds one still frame when motion is reduced. Nothing is fetched.
const AsciiWave = (() => {
  const RAMP = '▁▂▃▄▅▆▇', COLS = 12, LOOP = 2.4, live = new Set();
  let timer = 0;
  const frame = (t) => Array.from({ length: COLS }, (_, x) => {
    const a = Math.sin(2 * Math.PI * (t / LOOP - x / COLS)), b = Math.sin(2 * Math.PI * (2 * t / LOOP + x / 5));
    return RAMP[Math.round(((a + b) / 4 + .5) * (RAMP.length - 1))];
  }).join('');
  function tick() {
    for (const n of live) if (!n.isConnected) live.delete(n);
    if (!live.size || motion.matches) { clearInterval(timer); timer = 0; return; }
    const text = frame(performance.now() / 1000);
    for (const n of live) if (n.checkVisibility()) n.textContent = text;
  }
  return () => {
    const n = el('span', 'asciiwave', frame(.5));
    n.setAttribute('aria-hidden', 'true');
    live.add(n);
    if (!timer && !motion.matches) timer = setInterval(tick, 100);
    return n;
  };
})();
function loadingRow() {
  const li = el('li', 'empty', W.loading);
  li.prepend(AsciiWave());
  return li;
}
