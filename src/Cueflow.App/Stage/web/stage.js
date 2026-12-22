'use strict';
const $ = (s, r = document) => r.querySelector(s);
const $$ = (s, r = document) => [...r.querySelectorAll(s)];
const clamp = (v, a, b) => Math.min(b, Math.max(a, v));
const host = window.chrome?.webview;
const post = (m) => host?.postMessage(m);
const motion = matchMedia('(prefers-reduced-motion: reduce)');
// Less motion: asked for by Windows, or the stage's own light mode.
const reduced = { get matches() { return motion.matches || document.documentElement.classList.contains('lite'); }, addEventListener: (...a) => motion.addEventListener(...a) };
const narrow = matchMedia('(max-width: 1000px)');
const NEUTRAL = '#cfd2dc';

const Words = {
  uk: { queue: 'Черга', search: 'Пошук', lyrics: 'Текст пісні', exit: 'До міні-плеєра', settings: 'Налаштування', library: 'Бібліотека', like: 'Подобається', unlike: 'Прибрати з вподобаних', liked: 'Вподобані', playlists: 'Плейлисти', artists: 'Виконавці', back: 'Назад', loading: 'Завантажую…', signin: 'Увійти', signedOut: 'Увійдіть, і тут з’являться ваші плейлисти, вподобані та виконавці.', playall: 'Грати все', libempty: 'Тут поки порожньо', now: 'грає зараз', prev: 'Попередній трек', next: 'Наступний трек', play: 'Відтворити', pause: 'Пауза',
    mute: 'Вимкнути звук', unmute: 'Увімкнути звук', volume: 'Гучність', seek: 'Перемотування', close: 'Закрити', add: 'Додати в чергу', playNext: 'Грати наступним', addEnd: 'Додати в кінець черги', undo: 'Скасувати', byHand: 'Додано вами', move: 'Перемістити: тягніть або Alt + стрілки',
    covers: 'Обкладинки. Стрілки й колесо гортають, Enter або кнопка запускає', demo: 'Деморежим, без звуку', placeholder: 'Трек або виконавець', searching: 'Шукаю…', nothing: 'Нічого не знайдено',
    empty: 'Черга порожня. Знайдіть трек через пошук.', emptyMine: 'Тут лише те, що додасте ви. Перетягніть трек з бібліотеки чи пошуку або натисніть «+». Після останнього треку черга почнеться спочатку.', auto: 'Авто', mine: 'Моя', remove: 'Прибрати', clear: 'Очистити мою чергу', savePl: 'Зберегти як плейлист',
    myPlaylists: 'Мої плейлисти', newPlaylist: 'Новий плейлист', edit: 'Змінити', plName: 'Назва', cover: 'Обкладинка', coverFirst: 'Обкладинка першого треку', coverOwn: 'Моя картинка', upload: 'Завантажити свою картинку', badPicture: 'Не вдалося прочитати цю картинку', fromMine: 'Покласти треки з моєї черги', save: 'Зберегти', cancel: 'Скасувати', sure: 'Точно прибрати?', ownEmpty: 'Поки порожньо. Перетягніть сюди треки.', shuffleList: 'Грати впереміш', allToMine: 'Усе в мою чергу',
    shuffle: 'Перемішати', repeat: { off: 'Повтор вимкнено', all: 'Повторювати все', one: 'Повторювати трек' }, window: 'Звичайне вікно', minimize: 'Згорнути', full: 'На весь екран', look: 'Вигляд сцени', karaoke: 'Текст на весь екран', exportList: 'Зберегти у файл', importList: 'Відкрити з файлу', inWords: 'Вподобані, де є ці слова', byName: 'За назвою', mixes: 'Мікси для вас', radio: 'Радіо від цього треку', radioOf: (t) => `Радіо від «${t}»`, heard: 'Історія', stats: 'Статистика', historySearch: 'Пошук у прослуханому', historyEmpty: 'Тут з’являться треки, які ви слухали', nothing: 'Нічого не знайдено', today: 'сьогодні', yesterday: 'вчора',
    periods: { day: 'Сьогодні', week: 'Тиждень', month: 'Місяць', year: 'Рік', all: 'Увесь час' }, topArtists: 'Найчастіші виконавці', topTracks: 'Найчастіші треки',
    playsOf: (n) => `${n} ${n % 10 === 1 && n % 100 !== 11 ? 'прослуховування' : [2, 3, 4].includes(n % 10) && ![12, 13, 14].includes(n % 100) ? 'прослуховування' : 'прослуховувань'}`,
    minutesOf: (n) => `${n} хв`, hoursOf: (n) => `${String(n).replace('.', ',')} год`, karaokeHint: 'Esc або клік — назад', popular: 'Популярні', albums: 'Альбоми', follow: 'Підписатися', following: 'Ви підписані', allTracks: 'Усі треки', recommend: (n) => `Рекомендації на ${n}`, toCueflow: 'Назад до Cueflow', addMine: 'Додати в мою чергу', siteHint: 'Відкрийте трек, альбом або плейлист і додайте його у свою чергу',
    clock: 'Годинник', clockOn: 'Показувати', font: 'Шрифт', fontGroups: { sans: 'Прості', serif: 'Із засічками', hand: 'Рукописні', bold: 'Виразні', mono: 'Моноширинні' }, size: 'Розмір', color: 'Колір', place: 'Місце', h12: '12 годин', sec: 'Секунди', date: 'Дата', style: 'Поява', nextLine: 'Наступний рядок', colorWhite: 'Білий', colorCover: 'Як обкладинка', colorOwn: 'Свій колір', ownText: 'Вставити свій текст', textHint: 'Вставте текст пісні. Можна з часом: [00:12.50] рядок. Порожньо: шукати знову.', noTrack: 'Спочатку увімкніть трек',
    clockPlaces: { tc: 'Вгорі посередині', tl: 'Вгорі ліворуч', tr: 'Вгорі праворуч', bl: 'Внизу ліворуч', br: 'Внизу праворуч' }, lyricPlaces: { below: 'Під плеєром', above: 'Над обкладинками', bottom: 'Внизу екрана' }, styles: { fade: 'Плавно', slide: 'Знизу вгору', words: 'По слову', type: 'Друкарська машинка', karaoke: 'Караоке', lift: 'Підсвітка слів', focus: 'Із розмиття', wave: 'Хвиля', glow: 'Сяйво', stack: 'Каскад', drop: 'Падіння літер', unfold: 'З центру', flap: 'Табло', flip: 'Переворот 3D', pop: 'Пружні слова', caret: 'Курсор', shine: 'Промінь', zoom: 'З масштабу', hand: 'Від руки' }, backdrop: 'Фон', backdropMode: 'Режим', backdrops: { clip: 'Кліп', cover: 'Лише обкладинка' }, history: 'нещодавні', added: 'Додано в чергу', sources: 'Музичні платформи', open: 'Відкрити' , otherSignin: 'Увійти в іншу площадку', sleep: 'Таймер сну', sleepOff: 'Музика грає без обмеження.', sleepEnd: 'Кінець треку', sleepAtEnd: 'Пауза після цього треку.', sleepLeft: 'Пауза через', sleepMin: 'хв', deleted: 'Видалено:', fx: 'Звукові ефекти', fxNames: { off: 'Вимк.', nightcore: 'Nightcore', slowed: 'Slowed + Reverb', '8d': '8D', bass: 'Бас', echo: 'Відлуння', underwater: 'Під водою', radio: 'Старе радіо', karaoke: 'Мінус голос' }, fxRoom: 'Розмір залу', fxEchoMs: 'Крок відлуння', fxTurn: 'Коло 8D', fxMuffle: 'Приглушення', fxThin: 'Тонкий звук', fxWarmth: 'Теплий перегруз', fxWidth: 'Ширина стерео', fxKaraoke: 'Прибрати голос', fxKeepPitch: 'Швидкість без зміни тону', fxEq: 'Еквалайзер', fxReverb: 'Реверберація', fxSpeed: 'Швидкість', fxEcho: 'Відлуння', fx8d: '8D-звук', fxLimited: 'Цей сервіс віддає захищений звук, тому тут можна змінити лише швидкість. Еквалайзер та інші ефекти з’являться на YouTube Music, SoundCloud і ваших файлах.', explicit: 'Нецензурний вміст', toNow: 'До поточного треку' },
  en: { queue: 'Queue', search: 'Search', lyrics: 'Lyrics', exit: 'To the mini player', settings: 'Settings', library: 'Library', like: 'Like', unlike: 'Remove from liked', liked: 'Liked', playlists: 'Playlists', artists: 'Artists', back: 'Back', loading: 'Loading…', signin: 'Sign in', signedOut: 'Sign in to see your playlists, liked tracks and artists here.', playall: 'Play all', libempty: 'Nothing here yet', now: 'playing now', prev: 'Previous track', next: 'Next track', play: 'Play', pause: 'Pause',
    mute: 'Mute', unmute: 'Unmute', volume: 'Volume', seek: 'Seek', close: 'Close', add: 'Add to queue', playNext: 'Play next', addEnd: 'Add to the end of the queue', undo: 'Undo', byHand: 'Added by you', move: 'Move: drag, or Alt + arrows',
    covers: 'Covers. Arrows and the wheel browse, Enter or the button plays', demo: 'Demo mode, no sound', placeholder: 'Track or artist', searching: 'Searching…', nothing: 'Nothing found',
    empty: 'The queue is empty. Find a track with search.', emptyMine: 'Only what you add goes here. Drag a track from the library or search, or press “+”. After the last track the queue starts over.', auto: 'Auto', mine: 'Mine', remove: 'Remove', clear: 'Clear my queue', savePl: 'Save as a playlist',
    myPlaylists: 'My playlists', newPlaylist: 'New playlist', edit: 'Edit', plName: 'Name', cover: 'Cover', coverFirst: 'The first track’s cover', coverOwn: 'My picture', upload: 'Upload a picture', badPicture: 'This picture can’t be read', fromMine: 'Put in the tracks of my queue', save: 'Save', cancel: 'Cancel', sure: 'Really remove?', ownEmpty: 'Nothing here yet. Drag tracks here.', shuffleList: 'Play shuffled', allToMine: 'All to my queue',
    shuffle: 'Shuffle', repeat: { off: 'Repeat is off', all: 'Repeat all', one: 'Repeat this track' }, window: 'Ordinary window', minimize: 'Minimize', full: 'Whole screen', look: 'Stage appearance', karaoke: 'Lyrics on the whole screen', exportList: 'Save to a file', importList: 'Open from a file', inWords: 'Liked songs with these words', byName: 'By name', mixes: 'Mixes for you', radio: 'Radio from this track', radioOf: (t) => `Radio from “${t}”`, heard: 'History', stats: 'Statistics', historySearch: 'Search what you heard', historyEmpty: 'Tracks you listen to will appear here', nothing: 'Nothing found', today: 'today', yesterday: 'yesterday',
    periods: { day: 'Today', week: 'Week', month: 'Month', year: 'Year', all: 'All time' }, topArtists: 'Top artists', topTracks: 'Top tracks',
    playsOf: (n) => `${n} play${n === 1 ? '' : 's'}`, minutesOf: (n) => `${n} min`, hoursOf: (n) => `${n} h`, karaokeHint: 'Esc or a click: back', popular: 'Popular', albums: 'Albums', follow: 'Follow', following: 'Following', allTracks: 'All tracks', recommend: (n) => `Suggestions on ${n}`, toCueflow: 'Back to Cueflow', addMine: 'Add to my queue', siteHint: 'Open a track, an album or a playlist and add it to your queue',
    clock: 'Clock', clockOn: 'Show', font: 'Font', fontGroups: { sans: 'Plain', serif: 'Serif', hand: 'Handwritten', bold: 'Bold', mono: 'Monospaced' }, size: 'Size', color: 'Colour', place: 'Place', h12: '12 hours', sec: 'Seconds', date: 'Date', style: 'Appears', nextLine: 'Next line', colorWhite: 'White', colorCover: 'Like the cover', colorOwn: 'Own colour', ownText: 'Paste your own text', textHint: 'Paste the words. Times are fine too: [00:12.50] line. Empty: look them up again.', noTrack: 'Start a track first',
    clockPlaces: { tc: 'Top middle', tl: 'Top left', tr: 'Top right', bl: 'Bottom left', br: 'Bottom right' }, lyricPlaces: { below: 'Under the player', above: 'Above the covers', bottom: 'Bottom of the screen' }, styles: { fade: 'Smoothly', slide: 'From below', words: 'Word by word', type: 'Typewriter', karaoke: 'Karaoke', lift: 'Word highlight', focus: 'Focus in', wave: 'Wave', glow: 'Accent glow', stack: 'Line stack', drop: 'Letter drop', unfold: 'Centre unfold', flap: 'Split-flap', flip: '3D flip', pop: 'Word bounce', caret: 'Caret type', shine: 'Sweep shine', zoom: 'Zoom settle', hand: 'By hand' }, backdrop: 'Background', backdropMode: 'Mode', backdrops: { clip: 'Music video', cover: 'Cover only' }, history: 'recent', added: 'Added to the queue', sources: 'Music platforms', open: 'Open', otherSignin: 'Sign in to another platform', sleep: 'Sleep timer', sleepOff: 'Music plays with no limit.', sleepEnd: 'End of track', sleepAtEnd: 'Pause after this track.', sleepLeft: 'Pause in', sleepMin: 'min', deleted: 'Deleted:', fx: 'Sound effects', fxNames: { off: 'Off', nightcore: 'Nightcore', slowed: 'Slowed + Reverb', '8d': '8D', bass: 'Bass', echo: 'Echo', underwater: 'Underwater', radio: 'Old radio', karaoke: 'Instrumental' }, fxRoom: 'Room size', fxEchoMs: 'Echo time', fxTurn: '8D turn', fxMuffle: 'Muffle', fxThin: 'Thin sound', fxWarmth: 'Warm drive', fxWidth: 'Stereo width', fxKaraoke: 'Remove vocals', fxKeepPitch: 'Speed keeps pitch', fxEq: 'Equalizer', fxReverb: 'Reverb', fxSpeed: 'Speed', fxEcho: 'Echo', fx8d: '8D audio', fxLimited: 'This service plays protected sound, so only the speed can be changed here. The equalizer and other effects appear on YouTube Music, SoundCloud and your own files.', explicit: 'Explicit', toNow: 'Jump to playing track' },
};
let W = Words.uk;

// What really plays (S) and what the carousel looks at (focusKey) differ only while it is being turned.
const S = { items: [], current: -1, editable: false, kind: 'queue', track: null, playing: false, pos: 0, at: 0, dur: 0, volume: null, liked: null, service: null, platforms: [], lyrics: [], lyricsShift: 0, lyricsText: '', repeat: 'off', shuffle: false, demo: false };
let focusKey = null;

// ---------- small helpers ----------
const two = (n) => String(n).padStart(2, '0');
function fmt(s) {
  s = Math.max(0, Math.floor(s || 0));
  const h = Math.floor(s / 3600), m = Math.floor(s / 60) % 60;
  return h ? `${h}:${two(m)}:${two(s % 60)}` : `${m}:${two(s % 60)}`;
}
const hue = (s) => [...(s || '?')].reduce((a, c) => (a * 31 + c.codePointAt(0)) % 360, 7);
function el(tag, cls, text) {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text != null) e.textContent = text;
  return e;
}
function icon(id) {
  const ns = 'http://www.w3.org/2000/svg', s = document.createElementNS(ns, 'svg'), u = document.createElementNS(ns, 'use');
  u.setAttribute('href', '#' + id);
  s.append(u);
  return s;
}
const label = (e, text) => { e.setAttribute('aria-label', text); e.title = text; };
function explicitBadge() {
  const e = el('i', 'exp', 'E');
  label(e, W.explicit);
  return e;
}
function picture(item) {
  const blank = () => {
    const n = el('div', 'noart', ([...(item.title || '♪')][0] || '♪').toUpperCase());
    Pigments.paint(n, item);
    return n;
  };
  if (!item.art) return blank();
  const img = el('img');
  img.alt = '';
  img.draggable = false;
  img.loading = 'lazy'; // a queue can hold hundreds of covers
  img.onerror = () => img.replaceWith(blank());
  img.src = item.art;
  return img;
}
let toastTimer;
function toast(text, undo, action = W.undo) {
  const t = $('#toast');
  t.replaceChildren(el('span', '', text));
  if (undo) {
    const b = el('button', 'undo', action);
    b.onclick = () => { undo(); t.classList.remove('on'); };
    t.append(b);
  }
  t.classList.add('on');
  clearTimeout(toastTimer);
  toastTimer = setTimeout(() => t.classList.remove('on'), undo ? 6000 : 3600);
}
const store = (k, v) => { try { localStorage['stage.' + k] = JSON.stringify(v); } catch { /* private mode */ } };
const stored = (k, d) => { try { return JSON.parse(localStorage['stage.' + k] ?? 'null') ?? d; } catch { return d; } };
// What the owner just asked for, shown at once: the services take 1–5 s to report it, and until then their reports
// still describe what was before. Each wish ends when a report agrees with it, or after its time.
const Want = { playing: null, playingAt: -1e9, seek: null, seekAt: -1e9, track: null, trackAt: -1e9, from: null };
// While a track asked for opens, its time stays at zero: running ahead would only jump back when it really starts.
const position = () => Math.min(S.dur || 1e9, S.pos + (S.playing && !Want.track ? (performance.now() - S.at) / 1000 * (S.rate || 1) : 0));
const same = (a, b) => !!a && !!b && a.title === b.title && a.artist === b.artist;
const currentItem = () => S.items[S.current];

// ---------- background and accent ----------
let artNow = null, artGen = 0;
// The palette from the settings sets the accent; with "cover" the accent follows the cover as before.
// In artist mode the artist's photo gives the colour instead of the cover (artist.js).
let themeAccent = null, coverAccent = NEUTRAL, artistAccent = null;
const setAccent = (c) => { coverAccent = c; document.documentElement.style.setProperty('--accent', themeAccent || artistAccent || c); };
function applyTheme(t) {
  if (!t) return;
  const s = document.documentElement.style;
  s.setProperty('--m1', t.m1); s.setProperty('--m2', t.m2); s.setProperty('--m3', t.m3);
  s.setProperty('--surf', t.cover ? '#0f0f14' : `color-mix(in srgb, ${t.surface} 62%, #0b0b10)`);
  themeAccent = t.cover ? null : t.accent;
  setAccent(coverAccent);
}
async function setBackdrop(url) {
  if (url && url === artNow) return;
  artNow = url;
  const gen = ++artGen, [a, b] = $$('#bg .art');
  const next = a.classList.contains('on') ? b : a, prev = next === a ? b : a;
  const clear = () => { prev.classList.remove('on'); setAccent(S.track && !S.track.art ? Pigments.of(S.track).accent : NEUTRAL); }; // no cover: the letter cover's paint
  if (!url) { clear(); return; }
  const img = new Image();
  img.src = url;
  try { await img.decode(); } catch { if (gen === artGen) clear(); return; }
  if (gen !== artGen) return;
  // A wide, large picture is a poster on its own; a square cover becomes soft colour behind its sharp copy.
  const poster = img.naturalWidth >= 1200 && img.naturalWidth / img.naturalHeight > 1.3;
  next.classList.toggle('blur', !poster);
  next.style.backgroundImage = `url("${url}")`;
  next.classList.add('on');
  prev.classList.remove('on');
  setAccent(accentOf(img));
}
// The most present vivid hue of the cover, lifted to a lightness that reads on dark glass.
function accentOf(img) {
  const n = 40, c = el('canvas');
  c.width = c.height = n;
  const x = c.getContext('2d', { willReadFrequently: true });
  let d;
  try { x.drawImage(img, 0, 0, n, n); d = x.getImageData(0, 0, n, n).data; } catch { return NEUTRAL; }
  const bins = Array.from({ length: 24 }, () => [0, 0, 0]); // weight, sin, cos
  for (let i = 0; i < d.length; i += 4) {
    const r = d[i] / 255, g = d[i + 1] / 255, b = d[i + 2] / 255, mx = Math.max(r, g, b), k = mx - Math.min(r, g, b);
    if (k < 0.12) continue;
    let h = mx === r ? ((g - b) / k) % 6 : mx === g ? (b - r) / k + 2 : (r - g) / k + 4;
    h = (h * 60 + 360) % 360;
    const w = k * k * mx, t = bins[Math.floor(h / 15)], q = h * Math.PI / 180;
    t[0] += w; t[1] += Math.sin(q) * w; t[2] += Math.cos(q) * w;
  }
  const best = bins.reduce((a, b) => (b[0] > a[0] ? b : a));
  if (best[0] < 1.5) return NEUTRAL; // a grey cover keeps a neutral accent
  const h = (Math.atan2(best[1], best[2]) * 180 / Math.PI + 360) % 360;
  const l = h > 215 && h < 290 ? 74 : h > 50 && h < 190 ? 60 : 66;
  return `hsl(${h.toFixed(0)} 84% ${l}%)`;
}

// ---------- carousel ----------
const cards = new Map();
let P = 0, anim = 0; // P: which index sits in the middle, fractional while moving
const KEYS = [ // by distance from the middle: x, y, scale, angle, darkening, opacity
  { x: 0, y: 0, s: 1, r: 0, d: 0, o: 1 },
  { x: 156, y: 12, s: 0.8, r: 27, d: 0.2, o: 1 },
  { x: 264, y: 24, s: 0.62, r: 38, d: 0.46, o: 1 },
  { x: 330, y: 32, s: 0.5, r: 44, d: 0.7, o: 0 },
];
// Layout chooses the shape. Decks supplies the adjustable ones.
let deck = 'row';
function focusIndex() {
  const i = S.items.findIndex((t) => t.key === focusKey);
  return i < 0 ? clamp(S.current, 0, Math.max(0, S.items.length - 1)) : i;
}
function placeClassic(c, i, span) {
  const v = Decks.values[deck] || Decks.values.row, spread = (v.spread ?? 100) / 100;
  const off = i - P, a = Math.min(3, Math.abs(off)), side = Math.sign(off);
  const k = Math.min(2, Math.floor(a)), f = a - k, A = KEYS[k], B = KEYS[k + 1];
  const m = (p) => A[p] + (B[p] - A[p]) * f;
  // The focus setting makes the neighbours smaller, softer and darker on top of the shape's own look.
  const look = Decks.focus(v, a, deck === 'single' ? 1.22 - Math.min(1, a) * .3 : m('s'), m('d'));
  const angle = reduced.matches ? 0 : -m('r') * side, x = m('x') * side, sc = look.scale.toFixed(4);
  c.el.style.transform =
    deck === 'column' ? `translate(0px, ${((x * 1.1 + side * Math.min(1, a) * 122) * spread).toFixed(2)}px) rotateX(${(-angle * .9).toFixed(2)}deg) scale(${sc})`
    : deck === 'single' ? `translate(${(x * 1.7).toFixed(2)}px, 0px) scale(${sc})`
    : `translate(${(x * spread).toFixed(2)}px, ${m('y').toFixed(2)}px) rotateY(${angle.toFixed(2)}deg) scale(${sc})`;
  c.el.style.perspectiveOrigin = '';
  c.el.style.zIndex = 100 - Math.round(a * 10);
  c.el.style.opacity = deck === 'single' ? clamp(1 - a * 1.6, 0, 1) : span === 1 ? clamp(2 - a, 0, 1) : m('o');
  c.shade.style.opacity = look.dark;
  Decks.blur(c, look.blur);
  // A neighbour's caption keeps to the part of its card the middle one doesn't cover; far ones have none.
  const pad = Math.min(1, a) * 78 * spread;
  const across = deck === 'row';
  c.cap.style.paddingLeft = (across && side > 0 ? pad : 0) + 'px';
  c.cap.style.paddingRight = (across && side < 0 ? pad : 0) + 'px';
  c.cap.style.opacity = !across ? clamp(1 - a * 2, 0, 1) : a <= 1 ? 1 - a * 0.42 : clamp(0.58 - (a - 1) * 1.2, 0, 1);
}
function layout() {
  const span = innerWidth <= 640 ? 1 : 2, mid = Math.round(P);
  const first = Math.max(0, Math.ceil(P - span - 0.999)), last = Math.min(S.items.length - 1, Math.floor(P + span + 0.999));
  const poses = deck === 'fan' && Decks.frame(P, S.items.length, span);
  const indices = poses ? [...poses.keys()] : Array.from({ length: last - first + 1 }, (_, i) => first + i);
  const wanted = new Set(indices.map(i => S.items[i].key));
  for (const [key, c] of cards) if (!wanted.has(key)) { c.el.remove(); cards.delete(key); }
  for (const i of indices) {
    const item = S.items[i];
    let c = cards.get(item.key);
    if (!c) { c = makeCard(item); cards.set(item.key, c); $('#cards').append(c.el); }
    c.index = i;
    if (poses) Decks.place(c, poses.get(i));
    else placeClassic(c, i, span);
    c.el.classList.toggle('mid', i === mid);
    c.el.classList.toggle('other', i !== S.current);
    c.el.classList.toggle('now', i === S.current); // what plays is marked on its own cover, wherever the carousel looks
    c.go.tabIndex = i === mid && i !== S.current ? 0 : -1;
  }
}
function makeCard(item) {
  const c = { el: el('div', 'card'), shade: el('div', 'shade'), cap: el('div', 'cap'), go: el('button', 'go'), art: item.art, explicit: !!item.explicit, index: 0 };
  const cover = el('div', 'cover');
  c.go.append(icon('i-play'));
  label(c.go, `${W.play}: ${item.title}`);
  c.go.onclick = (e) => { e.stopPropagation(); playIndex(c.index); };
  cover.append(Pattern.on(picture(item), item), c.shade, c.go);
  const head = el('div', 'title');
  head.append(el('b', '', item.title));
  if (item.explicit) head.append(explicitBadge());
  c.cap.append(head, el('span', '', item.artist));
  c.el.append(cover, c.cap);
  c.el.dataset.key = item.key;
  return c;
}
function glide(to, ms = 300) {
  cancelAnimationFrame(anim);
  to = clamp(to, 0, Math.max(0, S.items.length - 1));
  if (Math.abs(to - P) < 0.001) { P = to; layout(); return; }
  if (reduced.matches) {
    P = to;
    layout();
    $('#cards').animate([{ opacity: 0 }, { opacity: 1 }], { duration: 140, easing: 'ease-out' });
    return;
  }
  if (Math.abs(to - P) > 4) P = to + Math.sign(P - to) * 4; // a long jump only travels the last stretch
  const from = P, t0 = performance.now();
  const step = (now) => {
    const t = clamp((now - t0) / ms, 0, 1);
    const ease = 1 - Math.pow(1 - t, 3);
    P = from + (to - from) * ease;
    layout();
    if (t < 1) anim = requestAnimationFrame(step);
  };
  anim = requestAnimationFrame(step);
}
// Turning the carousel only looks: arrows, wheel, a drag or a click on a side cover bring a cover to the middle,
// and Enter or its play button starts it. Left alone for a while, the carousel comes back to what plays.
let settle;
function browse(i, ms) {
  focusOn(i, ms);
  clearTimeout(settle);
  settle = setTimeout(() => { if (focusIndex() !== S.current && S.current >= 0) focusOn(S.current, 420); }, 12000);
}
function focusOn(i, ms) {
  if (!S.items.length) return;
  i = clamp(i, 0, S.items.length - 1);
  focusKey = S.items[i].key;
  glide(i, ms);
}

(() => { // swipe, drag, click, wheel
  const box = $('#carousel'), upright = () => deck === 'column';
  let d = null, wheel = 0, wheelAt = 0;
  box.addEventListener('pointerdown', (e) => {
    if (e.button) return;
    cancelAnimationFrame(anim);
    clearTimeout(settle);
    const at = upright() ? e.clientY : e.clientX, path = e.composedPath(), hit = (c) => path.find((n) => n.classList?.contains(c));
    d = { x: at, p: P, moved: false, vx: 0, lx: at, lt: e.timeStamp, card: hit('card')?.dataset.key, go: !!hit('go') };
  });
  box.addEventListener('pointermove', (e) => {
    if (!d) return;
    const at = upright() ? e.clientY : e.clientX, dx = at - d.x; // a column turns up and down
    if (!d.moved && Math.abs(dx) < 6) return;
    if (!d.moved) box.setPointerCapture(e.pointerId); // only now, so a plain press on the play button stays a click
    d.moved = true;
    box.classList.add('drag');
    if (e.timeStamp > d.lt) d.vx = 0.7 * (at - d.lx) / (e.timeStamp - d.lt) + 0.3 * d.vx;
    d.lx = at;
    d.lt = e.timeStamp;
    const max = Math.max(0, S.items.length - 1);
    const step = Decks.drag(deck);
    let p = d.p - dx / step;
    if (p < 0) p *= 0.3; else if (p > max) p = max + (p - max) * 0.3;
    P = deck === 'fan' ? clamp(p, -.45, max + .45) : p;
    layout();
  });
  const up = (e) => {
    if (!d) return;
    const g = d;
    d = null;
    box.classList.remove('drag');
    if (g.moved) { browse(Math.round(P - clamp(g.vx * 1.1, -1.4, 1.4)), 320); return; }
    if (g.go) return;
    const i = e.type === 'pointerup' ? S.items.findIndex((t) => t.key === g.card) : -1;
    browse(i >= 0 ? i : focusIndex());
  };
  box.addEventListener('pointerup', up);
  box.addEventListener('pointercancel', up);
  box.addEventListener('pointerleave', (e) => { if (d && !d.moved) up(e); });
  box.addEventListener('wheel', (e) => {
    e.preventDefault();
    if (e.timeStamp - wheelAt > 250) wheel = 0;
    wheelAt = e.timeStamp;
    wheel += Math.abs(e.deltaX) > Math.abs(e.deltaY) ? e.deltaX : e.deltaY;
    if (Math.abs(wheel) >= 60) { browse(focusIndex() + Math.sign(wheel)); wheel = 0; }
  }, { passive: false });
})();

// ---------- player ----------
let seeking = false, volTouched = -1e9, likeTouched = -1e9, modeTouched = -1e9, beforeMute = 0.6, followNext = false;
const paint = (r) => r.style.setProperty('--v', (100 * (r.value - r.min) / (r.max - r.min || 1)) + '%');
function renderPlayer() {
  if (S.tab === 'mix') mixBar(S.tabs.mix);
  controlsReady = true;
  syncProgress();
  const t = S.track, m = $('#mini');
  $('#ptitle').textContent = t?.title || '';
  $('#pexp').hidden = !(t?.explicit || (currentItem() && same(currentItem(), t) && currentItem().explicit));
  if ($('#partist').textContent !== (t?.artist || '')) $('#partist').replaceChildren(who(t?.artist));
  const small = t ? t.art || Pigments.picture(t) : null; // no cover: the same paint as its letter cover, not a hole
  if (!small) m.removeAttribute('src'); else if (m.getAttribute('src') !== small) m.src = small;
  document.body.classList.toggle('playing', S.playing);
  $('#ppicon').setAttribute('href', S.playing ? '#i-pause' : '#i-play');
  label($('[data-act=playpause]'), S.playing ? W.pause : W.play);
  $('#seek').disabled = !(S.dur > 0);
  $('#demo').hidden = !S.demo;
  const like = $('#like');
  like.style.visibility = S.track ? '' : 'hidden'; // always there while a track is: it never blinks when one changes
  like.classList.toggle('hot', !!S.liked);
  like.setAttribute('aria-pressed', !!S.liked);
  $('#likeicon').setAttribute('href', S.liked ? '#i-hearted' : '#i-heart');
  label(like, S.liked ? W.unlike : W.like);
  const sh = $('[data-act=shuffle]'), re = $('[data-act=repeat]');
  sh.classList.toggle('hot', S.shuffle);
  sh.setAttribute('aria-pressed', S.shuffle);
  re.classList.toggle('hot', S.repeat !== 'off');
  $('#repicon').setAttribute('href', S.repeat === 'one' ? '#i-repeat1' : '#i-repeat');
  label(re, W.repeat[S.repeat]);
  tick();
}
function tick() {
  const p = position(), r = $('#seek');
  if (!seeking) {
    const target = S.dur ? Math.round(1000 * p / S.dur) : 0;
    if (Number(r.value) !== target || !r.style.getPropertyValue('--v')) { r.value = target; paint(r); }
    const stamp = fmt(p);
    if (r.getAttribute('aria-valuetext') !== stamp) r.setAttribute('aria-valuetext', stamp);
    if ($('#tpos').textContent !== stamp) $('#tpos').textContent = stamp;
  }
  const duration = S.dur ? fmt(S.dur) : '';
  if ($('#tdur').textContent !== duration) $('#tdur').textContent = duration;
  lyricsTick(p);
}
let volumeShown, controlsReady = false;
function renderVolume(v) {
  volumeShown = v;
  const off = v == null || v < 0, muted = !off && v < 0.005;
  for (const r of $$('input.vol')) {
    r.disabled = off;
    if (!off) r.value = Math.round(v * 100);
    paint(r);
  }
  $('[data-act=mute]').disabled = off;
  $('#volicon').setAttribute('href', muted ? '#i-mute' : '#i-vol');
  label($('[data-act=mute]'), muted ? W.unmute : W.mute);
}
function setVolume(v) {
  S.volume = v;
  volTouched = performance.now();
  renderVolume(v);
  post({ cmd: 'volume', v });
}
$('#seek').addEventListener('input', (e) => {
  seeking = true;
  paint(e.target);
  $('#tpos').textContent = fmt(S.dur * e.target.value / 1000);
});
$('#seek').addEventListener('change', (e) => {
  seeking = false;
  S.pos = S.dur * e.target.value / 1000;
  S.at = performance.now();
  Want.seek = S.pos; Want.seekAt = S.at;
  lineShown = null;
  post({ cmd: 'seek', t: S.pos });
  tick();
});
for (const r of $$('input.vol')) r.addEventListener('input', () => setVolume(r.value / 100));

function playIndex(i) {
  const item = S.items[i];
  clearTimeout(settle);
  if (!item) return;
  focusOn(i);
  if (i === S.current && S.track) { act.playpause(); return; }
  if (S.demo) { demoPlay(i); return; }
  if (item.find) { openSearch(`${item.artist} ${item.title}`.trim()); return; } // no link to play it by: find it again
  showStarting(item);
  followNext = true;
  post({ cmd: 'play', q: S.queueId, index: i, key: item.key });
}
const act = {
  playpause() {
    S.pos = position();
    S.at = performance.now();
    S.playing = !S.playing;
    if (!S.demo) { Want.playing = S.playing; Want.playingAt = S.at; post({ cmd: 'playpause' }); }
    renderPlayer();
  },
  next() {
    if (S.demo) { demoPlay((S.current + 1) % S.items.length); return; }
    followNext = true;
    if (S.items[S.current + 1]) { focusOn(S.current + 1); showStarting(S.items[S.current + 1]); } // the list is in the order it plays, shuffled or not
    post({ cmd: 'next' });
  },
  prev() {
    if (S.demo) { demoPlay(position() > 3 ? S.current : (S.current + S.items.length - 1) % S.items.length); return; }
    followNext = true;
    if (position() > 3) { S.pos = 0; S.at = performance.now(); Want.seek = 0; Want.seekAt = S.at; tick(); }
    else if (S.items[S.current - 1]) { focusOn(S.current - 1); showStarting(S.items[S.current - 1]); }
    post({ cmd: 'prev' });
  },
  mute() {
    if (S.volume > 0.005) { beforeMute = S.volume; setVolume(0); } else setVolume(beforeMute);
  },
  queue() { toggleQueue(); },
  search() { if ($('#search').hidden) openSearch(); else closeSearch(); },
  karaoke() { karaoke(); },
  history() { History.toggle(); },
  radio() { if (!S.track) { toast(W.noTrack); return; } if (host) post({ cmd: 'radio', from: 'now' }); else toast(W.radioOf(S.track.title)); },
  lyrics() { const on = $('#lyrics').classList.contains('off'); showLyrics(on); store('lyrics', on); },
  exit() { post({ cmd: 'exit' }); },
  settings() { post({ cmd: 'settings' }); },
  library() { Library.toggle(); },
  look() { Sleep.close(); Fx.close(); Look.toggle(); },
  fx() { Sleep.close(); Fx.toggle(); },
  sleep() { Sleep.toggle(); },
  mode() { post({ cmd: 'mode', to: document.documentElement.classList.contains('window') ? 'full' : 'window' }); },
  minimize() { post({ cmd: 'minimize' }); },
  shuffle(on = !S.shuffle) { S.shuffle = on; modeTouched = performance.now(); renderPlayer(); post({ cmd: 'shuffle', on }); },
  repeat() {
    S.repeat = { off: 'all', all: 'one', one: 'off' }[S.repeat];
    modeTouched = performance.now();
    renderPlayer();
    toast(W.repeat[S.repeat]);
    post({ cmd: 'repeat', mode: S.repeat });
  },
  platforms() { showPlatforms($('#platforms').hidden); },
  like() { S.liked = !S.liked; likeTouched = performance.now(); renderPlayer(); post({ cmd: 'like', on: S.liked }); },
};
// ---------- the lyrics alone on the whole screen ----------
function karaoke(on = !document.documentElement.classList.contains('karaoke')) {
  document.documentElement.classList.toggle('karaoke', on);
  if (on) { showLyrics(true); Look.close(); closeSearch(false); if (Artist.shown) Artist.close(); toast(W.karaokeHint); }
  lineShown = null;
  tick();
}
function showLyrics(on) {
  $('#lyrics').classList.toggle('off', !on);
  $('[data-act=lyrics]').classList.toggle('on', on);
  $('[data-act=lyrics]').setAttribute('aria-pressed', on);
}
document.addEventListener('click', (e) => {
  if (document.documentElement.classList.contains('karaoke')) { karaoke(false); return; }
  const b = e.target.closest('[data-act]');
  if (!$('#platforms').hidden && !e.target.closest('#platforms, #platbtn')) showPlatforms(false);
  if (b) act[b.dataset.act]();
  else if (!$('#search').hidden && !e.target.closest('#search, #queue, #library, #artist')) closeSearch();
  if (!$('#look').hidden && !e.target.closest('#look, [data-act=look]') && e.target.isConnected) Look.toggle(false);
  if (Fx.open && !e.target.closest('#fx, [data-act=fx]') && e.target.isConnected) Fx.close();
  if (Sleep.open && !e.target.closest('#sleep, [data-act=sleep]') && e.target.isConnected) Sleep.close();
});
$('#shade').onclick = () => { if ($('#library').classList.contains('open')) Library.toggle(false); else toggleQueue(false); };

document.addEventListener('keydown', (e) => {
  const t = e.target;
  if (e.key === 'Escape') {
    if (document.documentElement.classList.contains('karaoke')) karaoke(false);
    else if (Own.open) Own.close();
    else if (History.shown) History.close();
    else if (Look.open) Look.close();
    else if (Fx.open) Fx.close();
    else if (Sleep.open) Sleep.close();
    else if (!$('#platforms').hidden) showPlatforms(false, true);
    else if (Artist.shown) Artist.close();
    else if (!$('#search').hidden) closeSearch();
    else if (narrow.matches && $('#library').classList.contains('open')) Library.toggle(false);
    else if (narrow.matches && $('#queue').classList.contains('open')) toggleQueue(false);
    return;
  }
  if (e.ctrlKey || e.metaKey || t.matches?.('input:not([type=range]), textarea, select')) return;
  const li = t.closest?.('#rows .row');
  if (li && (e.key === 'ArrowUp' || e.key === 'ArrowDown')) {
    const i = shownTab().items.findIndex((x) => x.key === li.dataset.key), d = e.key === 'ArrowUp' ? -1 : 1;
    e.preventDefault();
    if (!e.altKey) $('.pick', rows.node(i + d) || li).focus();
    else if (li.classList.contains('movable')) move(S.tab, i, i + d);
    return;
  }
  if (e.altKey || t.matches?.('input[type=range]')) return;
  if (e.key === 'ArrowLeft' || e.key === 'ArrowRight') { e.preventDefault(); browse(focusIndex() + (e.key === 'ArrowLeft' ? -1 : 1)); }
  else if (e.key === 'Enter' && t.id === 'carousel') playIndex(focusIndex());
  else if (e.key === ' ' && !t.closest?.('button')) { e.preventDefault(); act.playpause(); }
  else if (e.key === '/') { e.preventDefault(); openSearch(); }
});

// ---------- platforms: one icon, every service once ----------
// These logos are coloured circles themselves: shown as they are, without a disc behind.
const ROUND = new Set(['spotify', 'ytmusic']);
const COLORS = { spotify: '#1db954', soundcloud: '#ff5500', ytmusic: '#ff0033', applemusic: '#fa2d48', amazon: '#25d1da', deezer: '#a238ff', local: '#8b7cf6' };
function badge(id) {
  const b = el('span', 'badge');
  b.style.setProperty('--c', COLORS[id] || '#8a8a96');
  b.append(icon('p-' + (COLORS[id] ? id : 'other')));
  if (ROUND.has(id)) b.classList.add('full');
  return b;
}
let platformsShown = '';
function renderPlatforms() {
  const key = JSON.stringify([S.platforms, S.service, W.now]);
  if (key === platformsShown) return;
  platformsShown = key;
  const btn = $('#platbtn'), now = S.platforms.find((p) => p.id === S.service);
  btn.style.setProperty('--c', COLORS[S.service] || '#8a8a96');
  $('#platicon').setAttribute('href', '#p-' + (COLORS[S.service] ? S.service : 'other'));
  btn.classList.toggle('full', ROUND.has(S.service));
  label(btn, now ? `${W.sources}: ${now.name}` : W.sources);
  const rows = S.platforms.filter((p) => p.on || p.id === S.service).map((p) => {
    const b = el('button', 'plat-row');
    b.setAttribute('role', 'menuitem');
    b.append(badge(p.id), el('b', '', p.name), el('span', '', p.id === S.service ? W.now : p.on ? '' : W.signin));
    b.classList.toggle('now', p.id === S.service);
    b.onclick = () => {
      showPlatforms(false, true);
      if (p.on) Library.show(p.id); else post({ cmd: 'signin', id: p.id });
    };
    return b;
  });
  // The others are signed in to from the accounts page, not listed here.
  if (S.platforms.some((p) => !p.on && p.id !== S.service)) {
    const more = el('button', 'plat-row more');
    more.setAttribute('role', 'menuitem');
    more.append(icon('i-plus'), el('b', '', W.otherSignin));
    more.onclick = () => { showPlatforms(false, true); post({ cmd: 'accounts' }); };
    rows.push(more);
  }
  $('#platforms').replaceChildren(...rows);
  Library.tabs();
}
function showPlatforms(on, back) {
  $('#platforms').hidden = !on;
  $('#platbtn').setAttribute('aria-expanded', on);
  if (on) ($('#platforms .now') || $('#platforms button'))?.focus({ preventScroll: true });
  else if (back) $('#platbtn').focus({ preventScroll: true });
}
$('#platforms').addEventListener('keydown', (e) => {
  if (e.key !== 'ArrowDown' && e.key !== 'ArrowUp') return;
  e.preventDefault();
  e.stopPropagation();
  const all = $$('#platforms button');
  all[(all.indexOf(document.activeElement) + (e.key === 'ArrowDown' ? 1 : all.length - 1)) % all.length].focus();
});

// ---------- search ----------
let searchGen = 0, searchTimer;
function openSearch(q) {
  Artist.close();
  $('#search').hidden = false;
  $('#stage').classList.add('searching');
  $('[data-act=search]').classList.add('on');
  if (narrow.matches) setQueueOpen(false);
  post({ cmd: 'searchOpen' });
  const i = $('#search input');
  if (q != null) { i.value = q; runSearch(); }
  i.focus();
  i.select();
}
function closeSearch(focus = true) {
  if ($('#search').hidden) return;
  $('#search').hidden = true;
  $('#stage').classList.remove('searching');
  $('[data-act=search]').classList.remove('on');
  if (focus) $('[data-act=search]').focus({ preventScroll: true });
}
function runSearch() {
  clearTimeout(searchTimer);
  const q = $('#search input').value.trim(), gen = ++searchGen;
  if (!q) { $('#results').replaceChildren(); return; }
  $('#results').replaceChildren(el('li', 'empty', W.searching));
  if (host) { post({ cmd: 'search', q, gen }); return; }
  const n = q.toLowerCase();
  showResults(Demo.items.filter((t) => `${t.artist} ${t.title}`.toLowerCase().includes(n)));
}
// The list grows while the services answer. A row that is there already stays the same element in its place, so a click
// or the keyboard's focus on it is not lost.
let resultRows = new Map();
function showResults(items, done = true, words = []) {
  const list = $('#results'), top = list.scrollTop, before = resultRows;
  resultRows = new Map();
  const row = (t) => {
    const id = (t.line ? 'words ' : '') + t.key, sig = JSON.stringify({ ...t, art: null });
    let r = before.get(id);
    if (r?.sig !== sig) {
      r = { t, sig, li: trackRow(t, () => {
        closeSearch();
        if (host) { followNext = true; post({ cmd: 'playResult', key: t.key }); } else demoPlay(S.items.findIndex((k) => k.key === t.key));
      }, { from: 'search', key: t.key }, [plus(t, (where) => addTrack(t, { cmd: 'addResult', key: t.key }, where))]) };
    } else if (r.t.art !== t.art) { // its cover has come
      r.t.art = t.art;
      r.li.querySelector('.thumb').firstElementChild.replaceWith(picture(r.t));
    }
    resultRows.set(id, r);
    return r.li;
  };
  // Liked songs whose words hold the query: the line is shown in place of the artist.
  const said = (words || []).map((w) => row({ ...w, artist: `«${w.line}» · ${w.artist}` }));
  const rows = [...(said.length ? [el('li', 'head', W.inWords), ...said, el('li', 'head', W.byName)] : []), ...items.map(row)];
  if (!done) rows.push(el('li', 'empty', W.searching)); else if (!items.length) rows.push(el('li', 'empty', W.nothing));
  let at = list.firstElementChild;
  for (const li of rows) if (li === at) at = at.nextElementSibling; else list.insertBefore(li, at);
  while (at) { const next = at.nextElementSibling; at.remove(); at = next; }
  list.scrollTop = top;
}
$('#search form').onsubmit = (e) => { e.preventDefault(); runSearch(); };
$('#search input').addEventListener('input', () => { clearTimeout(searchTimer); searchTimer = setTimeout(runSearch, 320); });

// ---------- music video (YouTube's own embedded player, muted, behind everything) ----------
const Clip = (() => {
  const names = { '-1': 'unstarted', 0: 'ended', 1: 'playing', 2: 'paused', 3: 'buffering', 5: 'cued' };
  let player = null, ready = false, want = null, loading = false, hideTimer, dropTimer;
  // YouTube turns captions on by itself when the viewer used them before; the stage has its own lyrics line.
  const noCaptions = () => { try { player.setOption('captions', 'track', {}); player.unloadModule('captions'); } catch { /* module not loaded */ } };
  const show = (on) => $('#clip').classList.toggle('on', on);
  window.onYouTubeIframeAPIReady = () => {
    player = new YT.Player('yt', {
      host: 'https://www.youtube-nocookie.com',
      playerVars: { autoplay: 1, mute: 1, controls: 0, disablekb: 1, fs: 0, iv_load_policy: 3, playsinline: 1, rel: 0, cc_load_policy: 0 },
      events: {
        onReady: () => {
          ready = true;
          player.mute();
          player.getIframe().tabIndex = -1;
          if (want) load(want);
        },
        onApiChange: noCaptions,
        onStateChange: (e) => {
          if (!want) return;
          if (e.data === 1) noCaptions();
          post({ cmd: 'clip', state: names[e.data] || String(e.data), id: want.id });
          if (e.data === 1) show(true);
          if (e.data === 0) { player.seekTo(0, true); player.playVideo(); }
        },
        onError: (e) => {
          show(false);
          if (want) post({ cmd: 'clip', state: 'error:' + e.data, id: want.id });
        },
      },
    });
  };
  function load(c) {
    clearTimeout(hideTimer);
    want = c;
    clearTimeout(dropTimer);
    if (!ready) {
      if (window.YT?.Player) { if (!player) window.onYouTubeIframeAPIReady(); return; } // dropped before: made anew
      if (loading) return;
      loading = true;
      const s = el('script');
      s.src = 'https://www.youtube.com/iframe_api';
      s.onerror = () => { loading = false; s.remove(); };
      document.head.append(s);
      return;
    }
    show(false);
    player.loadVideoById({ videoId: c.id, startSeconds: c.t || 0 });
    if (!c.play) setTimeout(() => { if (want === c) player.pauseVideo(); }, 400);
  }
  return {
    load,
    sync(c) {
      if (!want) return;
      if (!ready) { load({ ...want, t: c.t, play: c.play }); return; }
      const d = player.getDuration?.() || 0, target = d > 0 ? c.t % d : c.t, st = player.getPlayerState();
      if (Math.abs((player.getCurrentTime?.() || 0) - target) > 1.5) player.seekTo(target, true);
      if (c.play && st !== 1 && st !== 3) player.playVideo();
      if (!c.play && st === 1) player.pauseVideo();
    },
    hide() {
      want = null;
      show(false);
      clearTimeout(hideTimer);
      hideTimer = setTimeout(() => { if (ready && !want) player.stopVideo(); }, 600);
      // No clip for a while: YouTube's player goes away (it holds a whole page of its own) and comes back when needed.
      clearTimeout(dropTimer);
      dropTimer = setTimeout(() => {
        if (want || !player) return;
        try { player.destroy(); } catch { }
        player = null; ready = false;
        if (!$('#yt')) $('#clip').append(Object.assign(el('div'), { id: 'yt' }));
      }, 20000);
    },
  };
})();
// A delayed cleanup for the previous track must not remove a new video's source.
const unloadVideo = new WeakMap();
function localVideo(url, which = '#localvideo') {
  const v = $(which);
  clearTimeout(unloadVideo.get(v));
  v.onplaying = v.onerror = null;
  v.classList.remove('on');
  if (!url) {
    unloadVideo.set(v, setTimeout(() => { v.removeAttribute('src'); v.load(); }, 850));
    return;
  }
  v.onplaying = () => v.classList.add('on');
  v.onerror = () => v.classList.remove('on');
  v.src = url;
  v.play().catch(() => {});
}

// ---------- state in ----------
let trackKey = null;
// Keep the server list separate from optimistic drags and deletes. A missed patch requests a full list.
const hostLists = new Map();
const frameBudget = (() => {
  let activeUntil = 0, economy = false, game = false, overloadedUntil = 0, measure = false;
  let frames = 0, start = 0, raf = 0, late = 0;
  function active() { activeUntil = performance.now() + 2400; }
  for (const n of ['pointerdown','wheel','keydown','pointermove']) addEventListener(n, active, { passive: true });
  function sample(t) {
    raf = 0;
    if (!measure || document.hidden) return;
    if (!start) start = t;
    else frames++;
    if (t - start >= 1000) {
      post({ cmd: 'fps', value: Math.round(frames * 1000 / (t - start)) });
      frames = 0; start = t;
    }
    raf = requestAnimationFrame(sample);
  }
  function sync() {
    if (raf) cancelAnimationFrame(raf);
    raf = frames = start = 0;
    if (measure && !document.hidden) raf = requestAnimationFrame(sample);
  }
  document.addEventListener('visibilitychange', sync);
  document.addEventListener('stage-prefs', ({detail: p}) => {
    economy = !!p.economy; game = !!p.game;
    if (measure !== !!p.measure) { measure = !!p.measure; sync(); }
  });
  return (now, elapsed) => {
    if (game) return 65;
    if (elapsed > 45 && elapsed < 300 && ++late >= 4) {
      overloadedUntil = now + 3500;
      late = 0;
    } else if (elapsed <= 38) late = Math.max(0, late - 1);
    if (now < overloadedUntil || economy) return 32;
    return now < activeUntil || S.playing ? 15.5 : 32;
  };
})();
function hostQueue(m) {
  const old = hostLists.get(m.id);
  const count = m.type === 'cursor' ? m.count : m.baseCount;
  if (count != null && (!old || old.items.length !== count)) {
    post({ cmd: 'queueSync' });
    return;
  }
  const data = m.type === 'cursor' ? { ...old, ...m } : { ...m };
  if (m.baseCount != null) data.items = old.items.slice(0, m.from).concat(m.items, old.items.slice(old.items.length - m.tail));
  hostLists.set(m.id, data);
  const items = data.items.slice();
  // Shared immutable rows, only materialize the manual block and a fallback cover.
  for (let i = data.current + 1; i <= data.current + data.manual && i < items.length; i++)
    items[i] = { ...items[i], manual: true };
  if (data.cover && items[data.current]) items[data.current] = { ...items[data.current], art: data.cover };
  const shown = { ...data, items };
  if (m.type === 'tab') {
    S.tabs[m.id] = shown;
    if (S.tab === m.id && (!S.demo || m.id === 'mix') && !Drag.on) renderQueue();
  } else {
    stopDemo();
    applyQueue(shown);
  }
}
function applyQueue(q) {
  const oldKey = currentItem()?.key, wasOnCurrent = !focusKey || focusKey === oldKey;
  const id = ['mine','mix'].includes(q.id) ? q.id : 'auto', switched = id !== S.queueId;
  Object.assign(S, { items: q.items, current: q.current, editable: q.editable, kind: q.kind || 'queue', queueId: id, driven: !!q.driven });
  S.tabs[id] = { items: q.items, current: q.current, editable: q.editable, kind: q.kind || 'queue' };
  if (switched) S.demo || showTab(id);
  for (const [k, c] of cards) {
    const it = S.items.find((t) => t.key === k);
    if (!it || it.art !== c.art || !!it.explicit !== c.explicit) { c.el.remove(); cards.delete(k); }
  }
  if (!Drag.on) renderQueue();
  $('#pexp').hidden = !(S.track?.explicit || (currentItem() && same(currentItem(), S.track) && currentItem().explicit));
  const now = currentItem()?.key;
  if (now && (now !== oldKey || wasOnCurrent || followNext)) focusKey = now; // another track started: bring it to the middle
  else if (!S.items.some((t) => t.key === focusKey)) focusKey = now ?? S.items[0]?.key ?? null;
  if (now !== oldKey) { followNext = false; showCurrentRow(); }
  glide(focusIndex(), 320);
}
// A track asked for is on screen at once (title, cover, time from zero) while its service opens it.
function showStarting(item) {
  if (!Want.track) Want.from = S.track; // the one playing before: while it is still reported, nothing new came yet
  Want.track = item; Want.trackAt = performance.now();
  Want.seek = null; Want.playing = null;
  Object.assign(S, { track: { key: item.key, title: item.title, artist: item.artist, art: item.art, ...(item.explicit ? { explicit: true } : {}) }, pos: 0, at: performance.now(), dur: item.dur || 0, playing: true });
  lineShown = null;
  document.body.classList.add('starting');
  setBackdrop(item.art || null);
  renderPlayer();
}
function applyState(s) {
  const now = performance.now();
  s = { ...s };
  if (Want.track) {
    if (s.track && (same(s.track, Want.track) || !same(s.track, Want.from))) Want.track = null; // ours, or another new one: the service has spoken
    else if (now - Want.trackAt < 15000) s = { ...s, track: S.track, pos: position(), dur: S.dur, playing: true }; // the one before is still reported
    else Want.track = null;
  }
  document.body.classList.toggle('starting', !!Want.track);
  if (Want.playing !== null) {
    if (s.playing === Want.playing || now - Want.playingAt > 3000) Want.playing = null;
    else s.playing = Want.playing, s.pos = position();
  }
  if (Want.seek !== null) {
    const expected = Want.seek + (S.playing ? (now - Want.seekAt) / 1000 * (S.rate || 1) : 0);
    if (Math.abs(s.pos - expected) <= 1.5 || now - Want.seekAt > 4000) Want.seek = null;
    else s.pos = expected;
  }
  const old = S.track;
  let repaint = !controlsReady || S.playing !== s.playing || S.dur !== s.dur || old?.key !== s.track?.key ||
    old?.title !== s.track?.title || old?.artist !== s.track?.artist || old?.art !== s.track?.art || old?.explicit !== s.track?.explicit;
  Object.assign(S, { playing: s.playing, pos: s.pos, at: now, dur: s.dur, track: s.track });
  S.service = s.service ?? null;
  S.rate = s.rate || 1;
  if ('fx' in s) Fx.state(s.fx, !!s.fxLimited);
  if ('sleep' in s) Sleep.state(s.sleep, s.sleepChoice);
  if (s.repeat && now - modeTouched > 1500) {
    repaint ||= S.repeat !== s.repeat || S.shuffle !== !!s.shuffle;
    S.repeat = s.repeat; S.shuffle = !!s.shuffle;
  }
  if (s.platforms) S.platforms = s.platforms;
  renderPlatforms();
  if (now - likeTouched > 4000) {
    repaint ||= S.liked !== (s.liked ?? null);
    S.liked = s.liked ?? null;
  }
  if (now - volTouched > 1500) { S.volume = s.volume; if (volumeShown !== s.volume) renderVolume(s.volume); }
  const key = s.track?.key ?? null;
  if (key !== trackKey) {
    trackKey = key;
    lineShown = null;
    Library.track();
    // A service's own queue may arrive a moment later: if the new track is already listed, move there at once.
    // Cueflow's queue tells its place itself, and a page that changes tracks names others on the way.
    if (!S.driven && s.track && !same(currentItem(), s.track)) {
      let i = S.items.findIndex((t, n) => n > S.current && same(t, s.track));
      if (i < 0) i = S.items.findIndex((t) => same(t, s.track));
      if (i >= 0) applyQueue({ id: S.queueId, items: S.items, current: i, editable: S.editable, kind: S.kind });
    }
  }
  setBackdrop(s.track?.art || currentItem()?.art || null);
  if (repaint) renderPlayer(); else tick();
}
function words(lang) {
  W = Words[lang] || Words.en;
  document.documentElement.lang = Words[lang] ? lang : 'en';
  for (const b of $$('#qtabs button')) b.textContent = W[b.dataset.tab];
  label($('#qsave'), W.savePl);
  label($('#qclear'), W.clear);
  $('#tileshead').textContent = W.myPlaylists;
  for (const [id, t] of [['#plname', W.plName], ['#plcovers', W.cover]]) $(id).setAttribute('aria-label', t);
  $('#plname').placeholder = W.plName;
  $('#plfrom span').textContent = W.fromMine;
  $('#pldelete').textContent = W.remove;
  $('#plcancel').textContent = W.cancel;
  $('#dialog [type=submit]').textContent = W.save;
  $('#siteclose span').textContent = W.toCueflow;
  $('#siteadd span').textContent = W.addMine;
  label($('#siteprev'), W.back);
  label($('#artclose'), W.close);
  label($('[data-act=mode]'), document.documentElement.classList.contains('window') ? W.full : W.window);
  label($('[data-act=minimize]'), W.minimize);
  Own.words();
  Look.words();
  label($('[data-act=fx]'), W.fx);
  label($('[data-act=sleep]'), W.sleep);
  if (Sleep.open) Sleep.toggle(true);
  if (Fx.open) Fx.toggle(true);
  $('#queue').setAttribute('aria-label', W.queue);
  $('#demo').textContent = W.demo;
  $('#carousel').setAttribute('aria-label', W.covers);
  $('#platforms').setAttribute('aria-label', W.sources);
  for (const a of ['prev', 'next', 'search', 'lyrics', 'settings', 'exit', 'shuffle', 'look']) label($(`[data-act=${a}]`), W[a]);
  label($('#qbtn'), W.queue);
  label($('#queue header .only-narrow'), W.close);
  label($('#libbtn'), W.library);
  label($('#library header .only-narrow'), W.close);
  Library.words();
  History.words();
  label($('[data-act=history]'), W.heard);
  label($('[data-act=radio]'), W.radio);
  renderPlatforms();
  $('#seek').setAttribute('aria-label', W.seek);
  for (const r of $$('input.vol')) r.setAttribute('aria-label', W.volume);
  $('#search input').placeholder = W.placeholder;
  $('#search input').setAttribute('aria-label', W.placeholder);
  $('#search').setAttribute('aria-label', W.search);
  for (const e of $$('.exp')) label(e, W.explicit);
  for (const m of $$('.rail .mark')) label(m, W.toNow);
}

// ---------- demo ----------
function demoPlay(i) {
  const t = S.items[i];
  if (!t) return;
  S.lyrics = Demo.lyrics;
  applyQueue({ id: S.queueId, items: S.items, current: i, editable: true, kind: 'queue' });
  focusOn(i, 320);
  applyState({ track: t, playing: true, pos: 0, dur: t.dur, volume: S.volume, liked: i === 2, service: 'spotify' });
}
function startDemo() {
  if (S.demo) return;
  S.demo = true;
  document.dispatchEvent(new Event('stage-demo'));
  S.volume = S.volume ?? 0.6;
  S.items = Demo.items.map((t) => ({ ...t }));
  P = 2;
  demoPlay(2);
  S.playing = false;
  S.pos = 0;
  renderPlayer();
}
function stopDemo() {
  if (!S.demo) return;
  Object.assign(S, { demo: false, items: [], current: -1, lyrics: [], track: null });
  document.dispatchEvent(new Event('stage-demo'));
  for (const id of ['auto', 'mine']) {
    if (!hostLists.has(id)) S.tabs[id] = { items: [], current: -1, editable: true, kind: 'queue' };
  }
  focusKey = null;
  trackKey = null;
  P = 0;
}

// ---------- host messages ----------
let hostState;
function receive(m) {
  switch (m.type) {
    case 'init':
      document.documentElement.classList.toggle('window', !!m.window);
      $('#modeicon').setAttribute('href', m.window ? '#i-max' : '#i-window');
      words(m.lang);
      Look.set(m.look);
      document.documentElement.style.setProperty('--safe-b', (m.safe || 0) + 'px');
      break;
    case 'demo': hostState = null; bootDone();
      if (m.platforms) S.platforms = m.platforms;
      startDemo();
      break;
    case 'state': hostState = m; stopDemo(); applyState(m); bootDone(); break;
    case 'position':
      if (hostState && !S.demo) {
        // Use the last authoritative controls so a failed seek / play can still roll back.
        hostState.pos = m.pos;
        if (Want.track || Want.playing !== null || Want.seek !== null || S.playing !== hostState.playing ||
            S.volume !== hostState.volume || S.liked !== hostState.liked || S.repeat !== hostState.repeat ||
            S.shuffle !== hostState.shuffle || S.track?.key !== hostState.track?.key) {
          applyState(hostState);
        } else {
          S.pos = m.pos;
          S.at = performance.now();
          tick();
        }
      }
      break;
    case 'mixStatus': mixStatus = m; if (S.tab === 'mix' && !Drag.on) renderQueue(); break;
    case 'queue': case 'cursor': case 'tab': hostQueue(m); break;
    case 'fx': Fx.set(m); break;
    case 'lyrics':
      if (S.demo) break;
      S.lyrics = m.lines;
      S.lyricsShift = m.shift || 0;
      S.lyricsText = m.text || '';
      lineShown = null;
      tick();
      break;
    case 'results': if (m.gen === searchGen) showResults(m.items, m.done, m.words); break;
    case 'lib': Library.lists(m); break;
    case 'libTracks': Library.items(m); break;
    case 'playlists': Own.set(m.items); break;
    case 'artist': Artist.set(m); break;
    case 'history': History.set(m); break;
    case 'site': Site.set(m); break;
    case 'library': Library.show(m.source); break;
    case 'alternative': toast(m.text, () => post({ cmd: 'playAlternative', gen: m.gen }), W.play); break;
    case 'notice': toast(m.text, m.undo ? () => post({ cmd: m.undo === true ? 'undoAdd' : m.undo }) : null); break;
    case 'search': openSearch(); break;
    case 'clip': Clip[m.op](m); break;
    case 'video': localVideo(m.url); break;
    case 'canvas': localVideo(m.url, '#canvas'); break;
    case 'prefs': {
      const root = document.documentElement;
      if (m.lang && W !== (Words[m.lang] || Words.en)) { words(m.lang); renderPlayer(); renderVolume(S.volume); }
      const changed = root.classList.contains('lite') !== !!m.lite;
      root.classList.toggle('lite', !!m.lite);
      applyTheme(m.theme);
      if (changed) layout();
      document.dispatchEvent(new CustomEvent('stage-prefs', { detail: m }));
      break;
    }
    case 'act': if (m.act === 'karaoke') karaoke(); else act.lyrics(); break;
    default: document.dispatchEvent(new CustomEvent('stage-' + m.type, { detail: m })); // the parts in their own files
  }
}
