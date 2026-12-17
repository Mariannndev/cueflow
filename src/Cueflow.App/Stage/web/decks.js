'use strict';

// The carousel's settings. In a row, a column and one cover the stage moves the covers itself (placeClassic in
// stage.js) and takes from here how far apart they stand and the focus: how much smaller, softer and darker the
// neighbours are. The fan places its own covers; bent more, it becomes an arc. Distances are for a 720px stage.
const Decks = (() => {
  const FOCUS = { side: [50, 100, 1, 100, '%'], blur: [0, 8, .5, 0, 'px'], dark: [0, 80, 1, 0, '%'] };
  const defs = {
    row: { spread: [80, 220, 5, 100, '%'], ...FOCUS },
    column: { spread: [80, 220, 5, 100, '%'], ...FOCUS },
    single: { ...FOCUS },
    fan: { distance: [68, 260, 2, 104, 'px'], angle: [0, 34, 1, 11, '°'], bend: [0, 60, 1, 12, 'px'], lean: [0, 32, 1, 12, '°'],
      swing: [0, 60, 1, 0, '°'], active: [1, 1.5, .01, 1, '×'], ...FOCUS },
  };
  const saved = stored('decks', null);
  const values = Object.fromEntries(Object.entries(defs).map(([key, d]) => [key, LookCards.fit(d, saved?.[key])]));
  const rad = Math.PI / 180;
  let width = 720;

  function set(key, change) {
    Object.assign(values[key], change);
    store('decks', values);
    layout();
  }

  const box = $('#carousel');
  new ResizeObserver(() => { width = box.getBoundingClientRect().width || 720; if (deck === 'fan') layout(); }).observe(box);

  // The focus on top of a shape's own look: a cover `a` places from the middle gets smaller, softer and darker.
  function focus(v, a, scale, dark) {
    const k = Math.min(a, 2);
    return { scale: scale * (v.side / 100) ** k, blur: v.blur * k, dark: 1 - (1 - dark) * (1 - v.dark / 100) ** Math.min(a, 3) };
  }
  const soft = () => !document.documentElement.classList.contains('lite') && !reduced.matches;

  // The fan: covers side by side, turned and lowered the further they are. With more bend and angle they hang on an
  // arc; the middle one can grow and the neighbours swing away from it in depth.
  function fan(v, off, a) {
    const near = Math.max(0, 1 - a), grow = 1 + (v.active - 1) * near * near * (3 - 2 * near);
    return { x: off * v.distance, y: v.bend * a * a, z: off * v.angle, lean: v.lean, turn: clamp(off, -1, 1) * v.swing,
      ...focus(v, a, (1 - .12 * a) * grow, .14 * a) };
  }
  function frame(p, n, span) {
    const v = values.fan, poses = new Map(), size = Math.min(1, width / 535);
    for (let i = Math.max(0, Math.floor(p) - span); i <= Math.min(n - 1, Math.ceil(p) + span); i++) {
      const off = i - p, a = Math.abs(off), pose = fan(v, off, a);
      pose.x *= width / 720;
      pose.y *= size;
      pose.scale *= size;
      // Spread wide or bent into an arc, the outer covers leave at the stage's edges and go down beside the player.
      const z = pose.z * rad, r = 120 * pose.scale * (Math.abs(Math.sin(z)) + Math.abs(Math.cos(z)));
      const gap = Math.min(width / 2 + r * .55 - Math.abs(pose.x), 300 - pose.y);
      pose.opacity = clamp(span + 1 - a, 0, 1) * clamp((gap - 3) / 60, 0, 1);
      if (pose.opacity <= 0) continue;
      pose.depth = a;
      pose.caption = i === Math.round(p) ? clamp(1 - 2 * a, 0, 1) : 0;
      poses.set(i, pose);
    }
    return poses;
  }
  function place(c, pose) {
    const { x, y, scale, z, turn, lean, depth, opacity, dark, caption } = pose;
    const style = c.el.style;
    style.transform = `translate(${x.toFixed(2)}px, ${y.toFixed(2)}px) perspective(1100px) rotateX(${lean}deg) rotateZ(${z}deg) rotateY(${turn}deg) scale(${scale.toFixed(4)})`;
    style.perspectiveOrigin = '';
    style.zIndex = 4000 - Math.round(depth * 1000);
    style.opacity = opacity;
    blur(c, pose.blur);
    c.shade.style.opacity = dark;
    c.cap.style.paddingLeft = c.cap.style.paddingRight = '';
    c.cap.style.opacity = caption;
  }
  function blur(c, px) {
    const b = soft() ? Math.round((px || 0) * 2) / 2 : 0;
    if (c.blur !== b) { c.el.style.filter = b ? `blur(${b}px)` : ''; c.blur = b; }
  }

  // How far a drag moves the carousel by one cover: the distance between two covers on screen.
  function drag(key) {
    const v = values[key] || values.row;
    if (key === 'fan') return v.distance * width / 720;
    return key === 'single' ? 260 : (key === 'column' ? 125 : 156) * v.spread / 100;
  }
  return { defs, values, set, frame, place, blur, focus, drag };
})();
