'use strict';
// The bare turntable shown when "My queue" holds nothing. The figure is drawn with Hairline's kernel
// (hairline-kernel.js, from github.com/lucasmarkes/hairline, kept unchanged); its source is between the marks.
const EmptyDeck = (() => {
  let figure = null, stage = null;
  const hairline = (f) => { figure = f; };
  (() => {
// ---- figure ----
/**
 * Turntable: a deck with a bare platter, for a queue with nothing in it. The
 * tonearm waits beside the platter; over it, the arm swings until its needle
 * stands at the pointer's distance from the spindle, and finds no record. The
 * slider is how high the arm rides.
 */
const {
  Cam, clamp, facing, fit, hull, poly, open, proj, rad, unproj, circ, rrect, ringAt, run, prism,
  disposer, mk, solid, put, flatDot, place, pointer, reflect, register, spring, stepS,
} = HL;

const W = 112, D = 88, H = 11;                 // the deck
const CX = 44, CY = 44, R = 35, TOP = H + 5;   // the platter
const PX = 96, PY = 18, L = 56, GAP = Math.hypot(CX - PX, CY - PY);
const BASE = Math.atan2(CY - PY, CX - PX), PARK = 45, BANDS = 6;

const at = (ring, x, y) => ring.map((q) => ({ ...q, u: q.u + x, v: q.v + y }));
/** The arm's turn away from the spindle, in degrees, that puts its needle r from the spindle. */
const turn = (r) => Math.acos((L * L + GAP * GAP - r * r) / (2 * L * GAP)) * 180 / Math.PI;

function mount({ stage, svg, read }, value) {
  const bag = disposer();
  let ride = value;

  const C = Cam(45, 0.5, 1.9);
  fit(C, [[0, 0, 0], [W, D, 0], [W, 0, 0], [0, D, 0], [0, 0, H], [PX, PY, 34]], 200, 160);
  const P = proj(C), front = facing(C);
  const g = mk("g", {}, svg);

  const deck = rrect(0, 0, W, D, 10, 10), rim = rrect(1.6, 1.6, W - 1.6, D - 1.6, 8.4, 10);
  reflect(svg, g, P, front, deck, 0, 14);
  put(solid(g), prism(P, front, deck, rim, 0, H));
  // the platter, its mat, and the label's place, bare
  put(solid(g), prism(P, front, at(circ(R, 64), CX, CY), at(circ(R - 1.8, 64), CX, CY), H + 1, TOP));
  mk("path", { d: poly(ringAt(P, at(circ(R - 6, 64), CX, CY), TOP)), class: "nf lo" }, g);
  mk("path", { d: poly(ringAt(P, at(circ(10, 40), CX, CY), TOP)), class: "nf lo" }, g);
  const pin = flatDot(g, C, 2.2, "dot");
  place(pin, P(CX, CY, TOP));
  // the arm's post
  put(solid(g), prism(P, front, at(circ(8, 40), PX, PY), at(circ(6.6, 40), PX, PY), H, H + 7));

  const arm = mk("g", {}, g);
  const tube = mk("path", { class: "sil" }, arm), line = mk("path", { class: "nf lo" }, arm);
  const weight = solid(arm), head = solid(arm);

  function draw(deg, lift) {
    const a = BASE - rad(deg), ux = Math.cos(a), uy = Math.sin(a), z = TOP + 5 + lift;
    const on = (s, r, n) => at(circ(r, n), PX + ux * s, PY + uy * s);
    tube.setAttribute("d", poly(hull(ringAt(P, on(-6, 1.8, 16), z).concat(ringAt(P, on(L - 6, 1.5, 16), z)))));
    line.setAttribute("d", open([P(PX + ux * 6, PY + uy * 6, z + 1), P(PX + ux * (L - 12), PY + uy * (L - 12), z + 1)]));
    put(weight, prism(P, front, on(-9, 5, 32), on(-9, 3.8, 32), z - 2.5, z + 2.5));
    // the head: a rounded block along the arm
    const turned = (ring) => ring.map((q) => ({
      u: PX + ux * (L + q.u) - uy * q.v, v: PY + uy * (L + q.u) + ux * q.v,
      nu: ux * q.nu - uy * q.nv, nv: uy * q.nu + ux * q.nv,
    }));
    put(head, prism(P, front, turned(rrect(-9, -4, 4, 4, 2.4, 6)), turned(rrect(-8, -3, 3, 3, 1.5, 6)), z - 3, z + 2));
  }

  const sa = spring(PARK), sz = spring(0);
  let last = "";
  const B = register(stage, (dt) => {
    const m1 = stepS(sa, dt), m2 = stepS(sz, dt), key = sa.x.toFixed(2) + sz.x.toFixed(2);
    if (key !== last) { last = key; draw(sa.x, sz.x); }
    return m1 || m2;
  });
  bag.add(B.unregister);
  draw(PARK, 0);

  function aim(p) {
    const [x, y] = p ? unproj(C, p[0], p[1], TOP) : [1e3, 1e3];
    const r = Math.hypot(x - CX, y - CY), over = r <= R + 4;
    sa.t = over ? turn(clamp(r, 9, R - 3)) : PARK;
    sz.t = over ? ride : 0;
    for (const el of [tube, head.sil, weight.sil]) el.classList.toggle("hi", over);
    pin.setAttribute("class", over ? "dot off" : "dot");
    read.textContent = over ? `band ${clamp(Math.ceil((R - clamp(r, 0, R - 0.1)) / R * BANDS), 1, BANDS)} · 0` : "rest";
    B.wake();
  }
  bag.add(pointer(stage, { move: aim, leave: () => aim(null) }));
  bag.add(() => svg.replaceChildren());

  return { set: (v) => { if (sz.t) sz.t = v; ride = v; B.wake(); }, destroy: bag.dispose };
}

hairline({
  name: "turntable",
  means: "A deck with no record on it: the arm follows the pointer over a bare platter.",
  rules: [1, 5, 8, 9],
  range: [0, 2, 5],
  tour: [[150, 150], [196, 168], null],
  mount,
});
// ---- end ----
  })();
  // One stage, moved into whichever row is drawn; its loop sleeps while it is out of sight.
  return () => {
    if (!stage) {
      HL.inject(document);
      stage = document.createElement('div');
      stage.className = 'deckfig';
      stage.dataset.hairline = figure.name;
      stage.dataset.hairlineTheme = 'dark';
      stage.setAttribute('aria-hidden', 'true'); // the sentence under it says it all
      const svg = HL.mk('svg', { viewBox: '0 0 400 320' }, stage);
      figure.mount({ stage, svg, read: { textContent: '' } }, figure.range[1]);
    }
    return stage;
  };
})();
