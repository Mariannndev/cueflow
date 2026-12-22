'use strict';
// The clock and the lyrics line: what they show, and how the owner wants them to look.

// Fonts that come with Windows and have every Ukrainian letter. [name, CSS stack, group, weight for one-weight faces,
// true when the font comes with Office (shown only where it is installed)].
const FONTS = {
  plain: ['Segoe UI', '"Segoe UI Variable Display", "Segoe UI", sans-serif', 'sans'],
  light: ['Segoe UI Light', '"Segoe UI Variable Display", "Segoe UI", sans-serif', 'sans', 300],
  slim: ['Bahnschrift', '"Bahnschrift Light Condensed", Bahnschrift, sans-serif', 'sans'],
  arial: ['Arial', 'Arial, sans-serif', 'sans'],
  calibri: ['Calibri', 'Calibri, "Segoe UI", sans-serif', 'sans'],
  candara: ['Candara', 'Candara, "Segoe UI", sans-serif', 'sans'],
  corbel: ['Corbel', 'Corbel, "Segoe UI", sans-serif', 'sans'],
  tahoma: ['Tahoma', 'Tahoma, sans-serif', 'sans'],
  verdana: ['Verdana', 'Verdana, sans-serif', 'sans'],
  trebuchet: ['Trebuchet MS', '"Trebuchet MS", sans-serif', 'sans'],
  lucida: ['Lucida Sans', '"Lucida Sans Unicode", sans-serif', 'sans', 400],
  franklin: ['Franklin Gothic', '"Franklin Gothic Medium", Arial, sans-serif', 'sans', 400],
  gothic: ['Century Gothic', '"Century Gothic", "Segoe UI", sans-serif', 'sans', 0, true],
  serif: ['Georgia', 'Georgia, serif', 'serif'],
  book: ['Cambria', 'Cambria, Georgia, serif', 'serif'],
  constantia: ['Constantia', 'Constantia, Georgia, serif', 'serif'],
  palatino: ['Palatino', '"Palatino Linotype", Georgia, serif', 'serif'],
  times: ['Times New Roman', '"Times New Roman", serif', 'serif'],
  sitka: ['Sitka', '"Sitka Banner", "Sitka Text", Georgia, serif', 'serif'],
  sylfaen: ['Sylfaen', 'Sylfaen, Georgia, serif', 'serif', 400],
  garamond: ['Garamond', 'Garamond, Georgia, serif', 'serif', 0, true],
  bookman: ['Bookman', '"Bookman Old Style", Georgia, serif', 'serif', 0, true],
  hand: ['Segoe Print', '"Segoe Print", "Comic Sans MS", cursive', 'hand'],
  pen: ['Segoe Script', '"Segoe Script", "Segoe Print", cursive', 'hand'],
  script: ['Gabriola', 'Gabriola, Georgia, serif', 'hand', 400],
  ink: ['Ink Free', '"Ink Free", "Segoe Print", cursive', 'hand', 400],
  comic: ['Comic Sans', '"Comic Sans MS", cursive', 'hand'],
  corsiva: ['Monotype Corsiva', '"Monotype Corsiva", Gabriola, serif', 'hand', 400, true],
  mistral: ['Mistral', 'Mistral, "Segoe Script", cursive', 'hand', 400, true],
  heavy: ['Impact', 'Impact, "Arial Black", sans-serif', 'bold', 400],
  black: ['Arial Black', '"Arial Black", Impact, sans-serif', 'bold', 900],
  segoeblack: ['Segoe UI Black', '"Segoe UI", sans-serif', 'bold', 900],
  condensed: ['Haettenschweiler', 'Haettenschweiler, Impact, sans-serif', 'bold', 400, true],
  mono: ['Consolas', 'Consolas, monospace', 'mono'],
  courier: ['Courier New', '"Courier New", monospace', 'mono'],
  console: ['Lucida Console', '"Lucida Console", Consolas, monospace', 'mono', 400],
};
// An Office font is offered only where it is installed: drawn in it, a line comes out wider or narrower than in the fallbacks.
const fontHere = (() => {
  const seen = {}, c = document.createElement('canvas').getContext('2d'), probe = 'Hamburgefonstiv Щастя 0123';
  const width = (stack) => { c.font = `40px ${stack}`; return c.measureText(probe).width; };
  return (key) => {
    const f = FONTS[key];
    if (!f[4]) return true;
    if (!(key in seen)) { const name = f[1].split(',')[0]; seen[key] = ['monospace', 'serif'].every(fb => width(`${name}, ${fb}`) !== width(fb)); }
    return seen[key];
  };
})();
const Look = (() => {
  const DEFAULT = {
    clock: { on: true, font: 'slim', size: 100, color: '', place: 'tc', h12: false, sec: false, date: false },
    lyrics: { style: 'fade', font: 'plain', size: 100, color: '', place: 'below', next: true },
    backdrop: 'clip',
  };
  const validStyle = (s) => (s && Object.hasOwn(Words.uk.styles, s) ? s : DEFAULT.lyrics.style);
  const validBackdrop = (b) => (b && Object.hasOwn(Words.uk.backdrops, b) ? b : DEFAULT.backdrop);
  const mix = (v) => {
    const lyrics = { ...DEFAULT.lyrics, ...v?.lyrics };
    lyrics.style = validStyle(lyrics.style);
    lyrics.size = clamp(+lyrics.size || DEFAULT.lyrics.size, 70, 300);
    return { clock: { ...DEFAULT.clock, ...v?.clock }, lyrics, backdrop: validBackdrop(v?.backdrop) };
  };
  let L = mix(stored('look', null)), saving;
  const box = $('#look');

  // Large lyrics stay inside the room left by the player and covers so big sizes never cover the buttons.
  function fitLyrics() {
    const y = $('#lyrics');
    if (!y) return;
    y.style.setProperty('--fit', 1);
    const r = y.getBoundingClientRect();
    if (!r.height || !r.width) return;
    let avail;
    if (document.documentElement.classList.contains('karaoke')) {
      avail = innerHeight - 64;
    } else {
      const d = $('#dock')?.getBoundingClientRect(), car = $('#carousel')?.getBoundingClientRect(), c = $('#clock');
      const place = y.dataset.place;
      if (place === 'below') {
        const dm = $('#demo'), floor = narrow.matches && d ? (dm && !dm.hidden ? Math.min(d.top, dm.getBoundingClientRect().top) : d.top) : innerHeight - 2;
        avail = floor - r.top - 10;
      } else if (place === 'bottom') {
        avail = narrow.matches && car ? r.bottom - (car.bottom - 14) - 8 : d ? r.bottom - d.bottom - 12 : innerHeight - 24;
      } else {
        const ceiling = c && !c.hidden && c.dataset.place === 'tc' ? Math.min(c.getBoundingClientRect().bottom + 8, r.bottom - 68) : 12;
        avail = r.bottom - Math.max(12, ceiling);
      }
    }
    let fit = 1;
    if (avail > 36 && r.height > avail) {
      fit = clamp(Math.sqrt(avail / r.height) * 0.96, 0.35, 1);
      y.style.setProperty('--fit', fit.toFixed(3));
      const r2 = y.getBoundingClientRect();
      if (r2.height > avail) {
        fit = clamp(fit * (avail / r2.height) * 0.96, 0.3, 1);
        y.style.setProperty('--fit', fit.toFixed(3));
      }
    }
    if (y.scrollWidth > y.clientWidth + 2) {
      fit = clamp(fit * (y.clientWidth / y.scrollWidth) * 0.96, 0.3, 1);
      y.style.setProperty('--fit', fit.toFixed(3));
    }
  }
  // The clock in a corner may meet the player (and its buttons) in a small window: then it steps aside.
  function room() {
    const c = $('#clock'), d = $('#dock');
    if (c && d) {
      c.classList.remove('crowded');
      if (!c.hidden) {
        const a = c.getBoundingClientRect(), b = d.getBoundingClientRect();
        if (a.width && a.left < b.right && b.left < a.right && a.top < b.bottom && b.top < a.bottom) c.classList.add('crowded');
      }
    }
    fitLyrics();
  }
  let roomAt = 0;
  const roomSoon = () => { cancelAnimationFrame(roomAt); roomAt = requestAnimationFrame(room); };
  addEventListener('resize', roomSoon);
  reduced.addEventListener('change', apply);
  try { const ro = new ResizeObserver(roomSoon); ro.observe($('#clock')); ro.observe($('#dock')); } catch { }
  $('#dock')?.addEventListener('transitionend', roomSoon);
  document.addEventListener('visibilitychange', () => { if (!document.hidden) roomSoon(); });
  document.fonts?.ready.then(roomSoon);

  function apply() {
    const c = $('#clock'), y = $('#lyrics'), K = L.clock, T = L.lyrics;
    c.hidden = !K.on;
    c.dataset.place = K.place;
    c.style.setProperty('--size', K.size / 100);
    const cf = FONTS[K.font] || FONTS.slim, tf = FONTS[T.font] || FONTS.plain;
    c.style.fontFamily = cf[1];
    c.style.fontWeight = cf[3] || (K.font === 'slim' ? 300 : 400);
    c.style.color = K.color === 'cover' ? 'var(--accent)' : K.color;
    y.dataset.place = T.place;
    y.dataset.style = reduced.matches ? 'fade' : validStyle(T.style);
    y.classList.toggle('solo', !T.next);
    y.style.setProperty('--size', T.size / 100);
    y.style.fontFamily = tf[1];
    if (tf[3]) y.style.setProperty('--lweight', tf[3]); else y.style.removeProperty('--lweight');
    y.style.setProperty('--ink', T.color === 'cover' ? 'var(--accent)' : T.color || '#f7f7fa');
    clock(true);
    if (typeof Backdrop !== 'undefined') Backdrop.apply(L.backdrop);
    roomSoon();
    lineShown = null;
    tick();
  }
  function change(part, key, value) {
    if (part) L[part][key] = value; else L[key] = value;
    apply();
    store('look', L);
    clearTimeout(saving);
    saving = setTimeout(() => post({ cmd: 'look', look: L }), 400);
  }

  // ---------- the panel ----------
  const field = (text, control) => { const l = el('label', 'field'); l.append(el('span', '', text), control); return l; };
  function select(part, key, options) {
    const s = el('select');
    s.dataset.gallery = key === 'place' ? part : key;
    for (const [v, t] of options) { const o = el('option', '', t); o.value = v; s.append(o); }
    s.value = part ? L[part][key] : L[key];
    s.onchange = () => change(part, key, s.value);
    return s;
  }
  // Fonts in groups, each name written in its own font; one the computer lacks is left out (unless it is the chosen one).
  function fontSelect(part, keys) {
    const s = el('select'), now = L[part].font;
    s.dataset.gallery = part + 'Font';
    for (const g of ['sans', 'serif', 'hand', 'bold', 'mono']) {
      const group = el('optgroup');
      group.label = W.fontGroups[g];
      for (const k of keys) {
        const f = FONTS[k];
        if (f[2] !== g || (!fontHere(k) && k !== now)) continue;
        const o = el('option', '', f[0]);
        o.value = k;
        o.style.fontFamily = f[1];
        if (f[3]) o.style.fontWeight = f[3];
        group.append(o);
      }
      if (group.children.length) s.append(group);
    }
    s.value = FONTS[now] ? now : part === 'clock' ? 'slim' : 'plain';
    s.style.fontFamily = (FONTS[s.value] || FONTS.plain)[1];
    s.onchange = () => { s.style.fontFamily = FONTS[s.value][1]; change(part, 'font', s.value); };
    return s;
  }
  function check(part, key) {
    const c = el('input', 'switch');
    c.type = 'checkbox';
    c.checked = part ? L[part][key] : L[key];
    c.onchange = () => { change(part, key, c.checked); if (key === 'on') render(); };
    return c;
  }
  function size(part, min, max) {
    const r = el('input');
    Object.assign(r, { type: 'range', min, max, step: 5 });
    r.value = L[part].size;
    paint(r);
    r.oninput = () => { paint(r); change(part, 'size', +r.value); };
    return r;
  }
  function color(part) {
    const w = el('span', 'colors'), now = L[part].color;
    const dot = (value, css, text) => {
      const b = el('button', 'dot');
      b.type = 'button';
      b.style.background = css;
      b.setAttribute('aria-pressed', now === value);
      label(b, text);
      b.onclick = () => { change(part, 'color', value); render(); };
      return b;
    };
    const own = el('input', 'dot');
    own.type = 'color';
    own.value = /^#/.test(now) ? now : '#ffd37a';
    own.classList.toggle('used', /^#/.test(now));
    label(own, W.colorOwn);
    own.oninput = () => {
      change(part, 'color', own.value);
      own.classList.add('used');
      for (const b of $$('button', w)) b.setAttribute('aria-pressed', false);
    };
    w.append(dot('', '#fff', W.colorWhite), dot('cover', 'var(--accent)', W.colorCover), own);
    return w;
  }
  function render() {
    const scroll = $('.look-body:not([hidden])', box)?.scrollTop || 0;
    const fonts = Object.keys(FONTS), B = [], K = [], T = [];
    B.push(field(W.backdropMode, select(null, 'backdrop', Object.entries(W.backdrops))));
    K.push(field(W.clockOn, check('clock', 'on')));
    if (L.clock.on) K.push(
      field(W.font, fontSelect('clock', fonts)), field(W.size, size('clock', 40, 160)), field(W.color, color('clock')),
      field(W.place, select('clock', 'place', Object.entries(W.clockPlaces))),
      field(W.h12, check('clock', 'h12')), field(W.sec, check('clock', 'sec')), field(W.date, check('clock', 'date')));
    T.push(
      field(W.style, select('lyrics', 'style', Object.entries(W.styles))), field(W.font, fontSelect('lyrics', fonts)), field(W.size, size('lyrics', 70, 300)),
      field(W.color, color('lyrics')), field(W.place, select('lyrics', 'place', Object.entries(W.lyricPlaces))), field(W.nextLine, check('lyrics', 'next')));
    const own = pill(W.ownText, 'i-edit', openText), full = pill(W.karaoke, 'i-text', (e) => { e.stopPropagation(); toggle(false); karaoke(true); });
    box.replaceChildren(LookCards.heading('backdrop', W.backdrop), ...B, LookCards.heading('clock', W.clock), ...K, LookCards.heading('lyrics', W.lyrics), ...T, own, full);
    document.dispatchEvent(new CustomEvent('look-render', { detail: box })); // the parts in their own files add theirs
    LookCards.mount(box, scroll);
  }
  function toggle(on = box.hidden) {
    if (on) render();
    box.hidden = !on;
    $('[data-act=look]').classList.toggle('on', on);
    $('[data-act=look]').setAttribute('aria-expanded', on);
  }

  // ---------- the owner's own words for the playing song ----------
  const text = $('#words');
  function openText() {
    toggle(false);
    if (!S.track) { toast(W.noTrack); return; }
    $('h3', text).textContent = `${S.track.artist} — ${S.track.title}`;
    $('textarea', text).value = S.lyricsText || '';
    text.hidden = false;
    $('textarea', text).focus();
  }
  $('form', text).onsubmit = (e) => {
    e.preventDefault();
    post({ cmd: 'lyricsText', text: $('textarea', text).value });
    text.hidden = true;
  };
  $('#wordscancel').onclick = () => { text.hidden = true; };
  document.addEventListener('look-rerender', () => { if (!box.hidden) render(); });

  return {
    toggle, apply, fit: fitLyrics,
    get open() { return !box.hidden || !text.hidden; },
    close() { toggle(false); text.hidden = true; },
    set(v) { if (v) { L = mix(v); apply(); } },
    get clock() { return L.clock; },
    get lyrics() { return L.lyrics; },
    get backdrop() { return L.backdrop; },
    words() {
      box.setAttribute('aria-label', W.look);
      $('#words textarea').placeholder = W.textHint;
      $('#wordscancel').textContent = W.cancel;
      $('#words [type=submit]').textContent = W.save;
      if (!box.hidden) render();
    },
  };
})();

// ---------- clock ----------
function clock(always) {
  const c = $('#clock'), K = Look.clock, d = new Date(), h = d.getHours();
  if (c.hidden) return;
  const time = `${K.h12 ? h % 12 || 12 : two(h)}:${two(d.getMinutes())}${K.sec ? ':' + two(d.getSeconds()) : ''}`;
  const day = K.date ? d.toLocaleDateString(document.documentElement.lang, { weekday: 'long', day: 'numeric', month: 'long' }) : '';
  const key = time + (K.h12 ? h < 12 ? 'AM' : 'PM' : '') + day;
  if (!always && c.dataset.now === key) return;
  c.dataset.now = key;
  const main = el('span', 'time', time);
  if (K.h12) main.append(el('small', '', h < 12 ? 'AM' : 'PM'));
  c.replaceChildren(main, ...(day ? [el('span', 'day', day)] : []));
}

// ---------- lyrics ----------
let lineShown = null, lineText = '';
function lyricsTick(p) {
  const L = S.lyrics, ms = (p - S.lyricsShift) * 1000;
  let i = -1;
  for (let a = 0, b = L.length - 1; a <= b;) {
    const m = (a + b) >> 1;
    if (L[m][0] <= ms) { i = m; a = m + 1; } else b = m - 1;
  }
  const line = i >= 0 ? L[i][1] : '', nextLine = L[i + 1]?.[1] || '', key = `${i}\n${line}\n${nextLine}`;
  if (key === lineShown) return;
  const prevText = lineShown === null ? '' : lineText;
  lineShown = key;
  lineText = line;
  const [now, aside] = voices(line), [next, nextAside] = voices(nextLine), [was, wasAside] = voices(prevText);
  const y = $('#lyrics'), prev = $('.prev', y), a = $('.now', y), b = $('.next', y);
  const raw = Look.lyrics.style;
  const style = reduced.matches || !Object.hasOwn(Words.uk.styles, raw) ? 'fade' : raw;
  y.dataset.style = style;
  b.replaceChildren(next, ...backing(nextAside));
  prev.textContent = style === 'stack' && prevText && prevText !== line ? was || wasAside : '';
  prev.className = 'prev';
  a.className = 'now';
  b.className = 'next';
  if (!now || style === 'fade' || style === 'slide' || style === 'focus' || style === 'glow' || style === 'stack' || style === 'unfold' || style === 'flip' || style === 'zoom') {
    a.replaceChildren(now || aside, ...backing(now ? aside : ''));
  } else if (style === 'hand' && Hand.can(now)) {
    const gap = (L[i + 1]?.[0] ?? L[i][0] + 5000) - L[i][0], gone = ms - L[i][0], len = Math.min(gap * .7, [...now].length * 75);
    a.replaceChildren(...Hand.write(now, len, gone), ...backing(aside, len - gone));
  } else if (style === 'hand') {
    a.replaceChildren(now || aside, ...backing(now ? aside : ''));
  } else if (style === 'shine') {
    const gap = (L[i + 1]?.[0] ?? L[i][0] + 5000) - L[i][0], gone = ms - L[i][0];
    const s = el('span', 'w', now);
    s.style.animationDuration = `${clamp(gap * 0.92, 700, 9000).toFixed(0)}ms`;
    s.style.animationDelay = `${(-gone).toFixed(0)}ms`;
    a.replaceChildren(s, ...backing(aside, Math.min(gap * 0.72, 1600) - gone));
  } else if (style === 'wave' || style === 'drop' || style === 'flap') {
    // Letters animate inside whole-word boxes so long lines still wrap cleanly at spaces.
    const tokens = now.split(/(\s+)/);
    let total = 0;
    for (const tok of tokens) if (!/^\s+$/.test(tok)) total += [...tok].length;
    const timed = style !== 'wave';
    const gap = timed ? (L[i + 1]?.[0] ?? L[i][0] + 5000) - L[i][0] : 0, gone = timed ? ms - L[i][0] : 0;
    const len = timed ? Math.min(gap * 0.65, Math.max(420, total * 42)) : 0;
    const step = timed ? len / (total || 1) : Math.min(44, Math.max(16, 920 / (total || 1)));
    let idx = 0;
    a.replaceChildren(...tokens.filter(Boolean).map((tok) => {
      if (/^\s+$/.test(tok)) return document.createTextNode(tok);
      const wb = el('span', 'wb');
      wb.append(...[...tok].map((ch) => {
        const s = el('span', 'w', ch);
        s.style.animationDelay = `${(idx++ * step - gone).toFixed(0)}ms`;
        return s;
      }));
      return wb;
    }), ...backing(aside, timed ? len - gone : 0));
  } else {
    // Words (or letters) share the line's time by their length; what has been sung already stands there at once.
    const letters = style === 'type' || style === 'caret', parts = letters ? [...now] : now.split(/(?<=\s)/), total = [...now].length || 1;
    const gap = (L[i + 1]?.[0] ?? L[i][0] + 5000) - L[i][0], gone = ms - L[i][0];
    const len = letters ? Math.min(gap * 0.7, total * 55) : clamp(gap * 0.88, 300, Math.max(900, total * 150));
    const step = Math.ceil(len / total + 10);
    let at = 0;
    const nodes = parts.map((w) => {
      const s = el('span', 'w', w), n = [...w].length, delay = `${(at / total * len - gone).toFixed(0)}ms`;
      s.style.animationDelay = delay;
      if (style === 'caret') { s.style.setProperty('--at', delay); s.style.setProperty('--step', `${step}ms`); }
      else if (style === 'karaoke') s.style.animationDuration = `${Math.max(60, n / total * len).toFixed(0)}ms`;
      else if (style === 'lift') s.style.animationDuration = `${clamp(n / total * len * 1.4, 380, 950).toFixed(0)}ms`;
      at += n;
      return s;
    });
    if (style === 'caret') {
      const caret = el('span', 'caret');
      caret.setAttribute('aria-hidden', 'true');
      caret.style.animationDelay = `${(len - gone).toFixed(0)}ms`;
      nodes.push(caret);
    }
    a.replaceChildren(...nodes, ...backing(aside, len - gone));
  }
  Look.fit();
  void a.offsetWidth; // starts the line's animation anew
  a.className = 'now in';
  a.classList.toggle('only-bv', !now && !!aside);
  if (style === 'stack' && prev.textContent) prev.className = 'prev out';
  if (style === 'stack' && next) b.className = 'next in-next';
}

// Backing vocals and shouts come in brackets: "I'm alive (alive!)". They stand aside, smaller and quieter.
function voices(line) {
  const side = [];
  const main = line.replace(/\s*\(([^()]*\S[^()]*)\)\s*/g, (_, v) => { side.push(v.trim()); return ' '; }).replace(/\s{2,}/g, ' ').trim();
  return [main, side.join(' · ')];
}
function backing(text, delay = 0) {
  if (!text) return [];
  const s = el('span', 'bv', text);
  if (delay > 0) { s.classList.add('later'); s.style.animationDelay = `${delay.toFixed(0)}ms`; }
  return [s];
}
