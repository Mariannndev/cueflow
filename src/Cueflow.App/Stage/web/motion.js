'use strict';
// The queue is drawn anew on every change. Each row is carried from where it was seen to its new place,
// so a removed, added or moved track can be followed with the eye. A change on the way starts from the current place.
const Motion = (() => {
  const EASE = 'cubic-bezier(.22, 1, .36, 1)';
  let tab = null, landed = null;
  const seen = (f) => { for (const li of $$('#rows .row')) f(li, li.dataset.key, li.getBoundingClientRect().top); };
  function rows(draw) {
    const still = tab !== S.tab || reduced.matches || document.hidden || document.documentElement.classList.contains('lite') || !$('#queue').classList.contains('open');
    tab = S.tab;
    if (still) { draw(); landed = null; return; }
    const was = new Map(), from = [], fresh = [];
    seen((li, key, top) => was.set(key, top));
    draw(); // makes new rows: what still moved the old ones goes with them
    let kept = 0;
    seen((li, key, top) => {
      if (!was.has(key)) { fresh.push(li); return; }
      kept++;
      const dy = was.get(key) - top;
      if (Math.abs(dy) > 1 && key !== landed) from.push([li, dy]); // a row dropped by hand already lies in its place
    });
    landed = null;
    if (!kept) return; // another list, not a change in this one
    // Only the start is given: every row ends as its own style has it (a played one is paler).
    for (const [li, dy] of from) li.animate([{ transform: `translateY(${dy}px)`, offset: 0 }], { duration: 340, easing: EASE });
    if (fresh.length <= 6) fresh.forEach((li, i) => li.animate([{ opacity: 0, transform: 'translateX(-10px)', offset: 0 }], { duration: 300, delay: i * 40, easing: EASE, fill: 'backwards' }));
  }
  return { rows, dropped(key) { landed = key; } };
})();
