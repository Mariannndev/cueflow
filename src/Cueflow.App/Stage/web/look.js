'use strict';
// The clock and the lyrics line: what they show, and how the owner wants them to look.

const FONTS = {
  slim: ['Bahnschrift', '"Bahnschrift Light Condensed", Bahnschrift, sans-serif'],
  plain: ['Segoe UI', '"Segoe UI Variable Display", "Segoe UI", sans-serif'],
  serif: ['Georgia', 'Georgia, serif'],
  book: ['Cambria', 'Cambria, Georgia, serif'],
  mono: ['Consolas', 'Consolas, monospace'],
  heavy: ['Impact', 'Impact, "Arial Black", sans-serif'],
  hand: ['Segoe Print', '"Segoe Print", "Comic Sans MS", cursive'],
  script: ['Gabriola', 'Gabriola, Georgia, serif'],
};
const Look = (() => {
  const DEFAULT = {
    clock: { on: true, font: 'slim', size: 100, color: '', place: 'tc', h12: false, sec: false, date: false },
    lyrics: { style: 'fade', font: 'plain', size: 100, color: '', place: 'below', next: true },
  };
  const validStyle = (s) => (s && Object.hasOwn(Words.uk.styles, s) ? s : DEFAULT.lyrics.style);
  const mix = (v) => {
    const lyrics = { ...DEFAULT.lyrics, ...v?.lyrics };
    lyrics.style = validStyle(lyrics.style);
    lyrics.size = clamp(+lyrics.size || DEFAULT.lyrics.size, 70, 300);
    return { clock: { ...DEFAULT.clock, ...v?.clock }, lyrics };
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
  setInterval(room, 5000); // the panels slide, the time grows a digit

  function apply() {
    const c = $('#clock'), y = $('#lyrics'), K = L.clock, T = L.lyrics;
    c.hidden = !K.on;
    c.dataset.place = K.place;
    c.style.setProperty('--size', K.size / 100);
    c.style.fontFamily = (FONTS[K.font] || FONTS.slim)[1];
    c.style.fontWeight = K.font === 'slim' ? 300 : 400;
    c.style.color = K.color === 'cover' ? 'var(--accent)' : K.color;
    y.dataset.place = T.place;
    y.dataset.style = reduced.matches ? 'fade' : validStyle(T.style);
    y.classList.toggle('solo', !T.next);
    y.style.setProperty('--size', T.size / 100);
    y.style.fontFamily = (FONTS[T.font] || FONTS.plain)[1];
    y.style.setProperty('--ink', T.color === 'cover' ? 'var(--accent)' : T.color || '#f7f7fa');
    clock(true);
    roomSoon();
    lineShown = null;
    tick();
  }
  function change(part, key, value) {
    L[part][key] = value;
    apply();
    store('look', L);
    clearTimeout(saving);
    saving = setTimeout(() => post({ cmd: 'look', look: L }), 400);
  }

  // ---------- the panel ----------
  const field = (text, control) => { const l = el('label', 'field'); l.append(el('span', '', text), control); return l; };
  function select(part, key, options) {
    const s = el('select');
    for (const [v, t] of options) { const o = el('option', '', t); o.value = v; s.append(o); }
    s.value = L[part][key];
    s.onchange = () => change(part, key, s.value);
    return s;
  }
  function check(part, key) {
    const c = el('input', 'switch');
    c.type = 'checkbox';
    c.checked = L[part][key];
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
    own.oninput = () => { change(part, 'color', own.value); own.classList.add('used'); };
    w.append(dot('', '#fff', W.colorWhite), dot('cover', 'var(--accent)', W.colorCover), own);
    return w;
  }
  function render() {
    const fonts = Object.entries(FONTS).map(([k, v]) => [k, v[0]]), K = [], T = [];
    K.push(field(W.clockOn, check('clock', 'on')));
    if (L.clock.on) K.push(
      field(W.font, select('clock', 'font', fonts)), field(W.size, size('clock', 40, 160)), field(W.color, color('clock')),
      field(W.place, select('clock', 'place', Object.entries(W.clockPlaces))),
      field(W.h12, check('clock', 'h12')), field(W.sec, check('clock', 'sec')), field(W.date, check('clock', 'date')));
    T.push(
      field(W.style, select('lyrics', 'style', Object.entries(W.styles))), field(W.font, select('lyrics', 'font', fonts)), field(W.size, size('lyrics', 70, 300)),
      field(W.color, color('lyrics')), field(W.place, select('lyrics', 'place', Object.entries(W.lyricPlaces))), field(W.nextLine, check('lyrics', 'next')));
    const own = pill(W.ownText, 'i-edit', openText), full = pill(W.karaoke, 'i-text', (e) => { e.stopPropagation(); toggle(false); karaoke(true); });
    box.replaceChildren(el('h3', '', W.clock), ...K, el('h3', '', W.lyrics), ...T, own, full);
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

  return {
    toggle, apply, fit: fitLyrics,
    get open() { return !box.hidden || !text.hidden; },
    close() { toggle(false); text.hidden = true; },
    set(v) { if (v) { L = mix(v); apply(); } },
    get clock() { return L.clock; },
    get lyrics() { return L.lyrics; },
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
  if (!now || style === 'fade' || style === 'slide' || style === 'focus' || style === 'glow' || style === 'stack') {
    a.replaceChildren(now || aside, ...backing(now ? aside : ''));
  } else if (style === 'wave') {
    // Letters ripple inside whole-word boxes so long lines still wrap cleanly at spaces.
    const tokens = now.split(/(\s+)/);
    let total = 0;
    for (const tok of tokens) if (!/^\s+$/.test(tok)) total += [...tok].length;
    const step = Math.min(44, Math.max(16, 920 / (total || 1)));
    let idx = 0;
    a.replaceChildren(...tokens.filter(Boolean).map((tok) => {
      if (/^\s+$/.test(tok)) return document.createTextNode(tok);
      const wb = el('span', 'wb');
      wb.append(...[...tok].map((ch) => {
        const s = el('span', 'w', ch);
        s.style.animationDelay = `${(idx++ * step).toFixed(0)}ms`;
        return s;
      }));
      return wb;
    }), ...backing(aside));
  } else {
    // Words (or letters) share the line's time by their length; what has been sung already stands there at once.
    const letters = style === 'type', parts = letters ? [...now] : now.split(/(?<=\s)/), total = [...now].length || 1;
    const gap = (L[i + 1]?.[0] ?? L[i][0] + 5000) - L[i][0], gone = ms - L[i][0];
    const len = letters ? Math.min(gap * 0.7, total * 55) : clamp(gap * 0.88, 300, Math.max(900, total * 150));
    let at = 0;
    a.replaceChildren(...parts.map((w) => {
      const s = el('span', 'w', w), n = [...w].length;
      s.style.animationDelay = `${(at / total * len - gone).toFixed(0)}ms`;
      if (style === 'karaoke') s.style.animationDuration = `${Math.max(60, n / total * len).toFixed(0)}ms`;
      else if (style === 'lift') s.style.animationDuration = `${clamp(n / total * len * 1.4, 380, 950).toFixed(0)}ms`;
      at += n;
      return s;
    }), ...backing(aside, len - gone));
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
