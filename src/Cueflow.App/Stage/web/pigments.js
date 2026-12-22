'use strict';
// A track or playlist without a picture gets two pigments from its name, mixed as paint (Spectral.js):
// blue with yellow turns green on the way, not grey. The same name always gets the same pair.
const Pigments = (() => {
  const TUBES = ['#1f4fa3', '#0b7f8c', '#c8324f', '#b57a16', '#3f8f63', '#7a4a9e', '#c24a22', '#2f3f73'], INK = '#12121a', known = new Map();
  const mix = (a, b, t) => spectral.mix([new spectral.Color(a), 1 - t], [new spectral.Color(b), t]).toString();
  function of(item) {
    const id = `${item.artist || ''}|${item.title || ''}`;
    if (known.has(id)) return known.get(id);
    const a = hue(item.title || '?') % TUBES.length, b = (a + 1 + hue((item.artist || '') + id.length) % (TUBES.length - 1)) % TUBES.length;
    const [x, y] = [TUBES[a], TUBES[b]], middle = mix(x, y, .5);
    const set = { from: mix(x, INK, .18), middle: mix(middle, INK, .3), to: mix(y, INK, .5), accent: lift(middle) };
    if (known.size > 400) known.clear();
    known.set(id, set);
    return set;
  }
  // The mixed colour, light enough to read on dark glass.
  const lift = (c) => `oklch(from ${c} .76 clamp(.09, c, .17) h)`;
  function paint(node, item) {
    const p = of(item);
    node.style.setProperty('--p1', p.from); node.style.setProperty('--p2', p.middle); node.style.setProperty('--p3', p.to);
  }
  function picture(item) {
    const p = of(item);
    return 'data:image/svg+xml,' + encodeURIComponent(`<svg xmlns="http://www.w3.org/2000/svg" width="96" height="96"><linearGradient id="g" x2="1" y2="1"><stop stop-color="${p.from}"/><stop offset=".52" stop-color="${p.middle}"/><stop offset="1" stop-color="${p.to}"/></linearGradient><rect width="96" height="96" fill="url(#g)"/></svg>`);
  }
  return { of, paint, picture };
})();
