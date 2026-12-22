'use strict';
// The queue is drawn anew on every change. GSAP carries each row from where it was seen to its new place,
// so a removed, added or moved track can be followed with the eye. A change on the way starts from the current place.
const Motion = (() => {
  let tab = null, landed = null;
  const seen = (f) => { for (const li of $$('#rows .row')) f(li, li.dataset.key, li.getBoundingClientRect().top); };
  function rows(draw) {
    const still = tab !== S.tab || reduced.matches || document.hidden || document.documentElement.classList.contains('lite') || !$('#queue').classList.contains('open');
    tab = S.tab;
    if (still) { draw(); landed = null; return; }
    const was = new Map(), from = [], fresh = [];
    seen((li, key, top) => { was.set(key, top); gsap.killTweensOf(li); });
    draw();
    let kept = 0;
    seen((li, key, top) => {
      if (!was.has(key)) { fresh.push(li); return; }
      kept++;
      const dy = was.get(key) - top;
      if (Math.abs(dy) > 1 && key !== landed) from.push([li, dy]); // a row dropped by hand already lies in its place
    });
    landed = null;
    if (!kept) return; // another list, not a change in this one
    for (const [li, dy] of from) gsap.from(li, { y: dy, duration: .34, ease: 'power4.out', clearProps: 'transform' });
    if (fresh.length && fresh.length <= 6) gsap.from(fresh, { opacity: 0, x: -10, duration: .3, ease: 'power4.out', stagger: .04, clearProps: 'opacity,transform' });
  }
  return { rows, dropped(key) { landed = key; } };
})();
