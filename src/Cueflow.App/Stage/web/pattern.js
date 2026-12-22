'use strict';
// Big covers without a picture: a pattern of quarter circles drawn by css-doodle in the name's own two pigments.
// The seed comes from the name, so a playlist keeps its pattern. Small rows keep the letter: hundreds of patterns would be slow.
const Pattern = (() => {
  const RULES = `
    :doodle { @grid: 5 / 100%; overflow: hidden; }
    margin: -.4px;
    background: @pick(var(--p1), var(--p2), var(--p3), color-mix(in oklab, var(--p1) 72%, #fff));
    :after {
      content: ''; position: absolute; inset: 0;
      background: @pick(var(--p3), var(--p1), var(--p2), color-mix(in oklab, var(--p2) 62%, #fff));
      border-radius: @pick(100% 0 0 0, 0 100% 0 0, 0 0 100% 0, 0 0 0 100%, 50%, 100% 0 100% 0);
    }`;
  let loading;
  const load = () => (loading ||= new Promise((done, fail) => {
    const s = el('script');
    s.src = 'css-doodle.min.js';
    s.onload = done;
    s.onerror = fail;
    document.head.append(s);
  }));
  // Draws over the letter of a cover; if the library does not come, the letter stays.
  function on(cover, item) {
    if (item.art) return cover;
    const n = cover.matches('.noart') ? cover : $('.noart', cover);
    load().then(() => {
      const d = document.createElement('css-doodle');
      d.setAttribute('seed', String(hue(item.title || '?') * 367 + [...(item.title || '')].length));
      d.setAttribute('aria-hidden', 'true');
      d.textContent = RULES;
      n.replaceChildren(d);
      n.classList.add('drawn');
    }).catch(() => {});
    return cover;
  }
  return { on };
})();
