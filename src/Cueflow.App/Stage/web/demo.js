// Demo data: six generated covers, each with its own shape and colour. Used when the page runs without Cueflow,
// or when Cueflow has nothing to show yet. There is no audio: time just passes.
const Demo = (() => {
  const svg = (body) => 'data:image/svg+xml;charset=utf-8,' + encodeURIComponent(
    `<svg xmlns="http://www.w3.org/2000/svg" width="600" height="600" viewBox="0 0 600 600">${body}</svg>`);
  const many = (n, f) => Array.from({ length: n }, (_, i) => f(i)).join('');

  const lime = svg(`<rect width="600" height="600" fill="#11150b"/>` +
    many(15, (i) => `<ellipse cx="${300 + i * 7}" cy="${330 - i * 5}" rx="${300 - i * 19}" ry="${250 - i * 15}" fill="none" stroke="#b9f227" stroke-width="${2 + i * 0.9}" transform="rotate(${i * 7} 300 300)"/>`));
  const teal = svg(`<defs><linearGradient id="g" x2="0" y2="1"><stop stop-color="#d7fff6"/><stop offset="1" stop-color="#35c9c2"/></linearGradient></defs><rect width="600" height="600" fill="url(#g)"/><circle cx="430" cy="150" r="62" fill="#fff"/>` +
    many(6, (i) => `<path d="M0 ${270 + i * 56} C120 ${200 + i * 60} 210 ${350 + i * 48} 330 ${268 + i * 58} S520 ${220 + i * 62} 600 ${300 + i * 52} V600 H0Z" fill="hsl(${178 + i * 4} ${62 + i * 4}% ${46 - i * 7}%)"/>`));
  const rose = svg(`<defs><linearGradient id="g" x2="0" y2="1"><stop stop-color="#2a0618"/><stop offset="1" stop-color="#8e0f3c"/></linearGradient><linearGradient id="s" x2="0" y2="1"><stop stop-color="#ffd0b0"/><stop offset="1" stop-color="#ff2e63"/></linearGradient></defs><rect width="600" height="600" fill="url(#g)"/><circle cx="300" cy="290" r="190" fill="url(#s)"/>` +
    many(7, (i) => `<rect y="${300 + i * 27}" width="600" height="${5 + i * 3}" fill="#6d0c31"/>`));
  const amber = svg(`<rect width="600" height="600" fill="#f3e3c3"/><path d="M60 600V290a130 130 0 0 1 260 0v310z" fill="#e8741e"/><path d="M110 600V300a80 80 0 0 1 160 0v300z" fill="#7a2410"/><path d="M320 600V390a110 110 0 0 1 220 0v210z" fill="#f0a52c"/><path d="M370 600V400a60 60 0 0 1 120 0v200z" fill="#3b1a12"/><circle cx="440" cy="150" r="70" fill="#d5401b"/>`);
  const violet = svg(`<rect width="600" height="600" fill="#1a1038"/>` + many(15 * 15, (i) => {
    const x = i % 15, y = Math.floor(i / 15), d = Math.hypot(x - 9, y - 5);
    return `<circle cx="${20 + x * 40}" cy="${20 + y * 40}" r="${Math.max(2, 19 - d * 1.9).toFixed(1)}" fill="hsl(${262 + y * 3} 88% ${(76 - d * 2.4).toFixed(0)}%)"/>`;
  }));
  const ice = svg(`<rect width="600" height="600" fill="#dfe8f2"/><path d="M0 600 250 60l70 190z" fill="#24364f"/><path d="M250 60l70 190 110 350H210z" fill="#4c78b5"/><path d="M600 600 400 190l-80 60 70 350z" fill="#8fb6e3"/><path d="M400 190 600 600V330z" fill="#16243a"/>`);

  const t = (id, title, artist, art, dur, explicit) => ({ key: 'demo' + id, title, artist, art, dur, ...(explicit ? { explicit: true } : {}) });
  return {
    items: [
      t(1, 'Неонова трава', 'Зелений шум', lime, 214),
      t(2, 'Глибше води', 'Тихий залив', teal, 187),
      t(3, 'Сонце після півночі', 'Марта Вогонь', rose, 241, true),
      t(4, 'Арки старого міста, де ми загубили літо', 'Південний двір', amber, 203, true),
      t(5, 'Тисяча вікон', 'Нічний трамвай', violet, 176),
      t(6, 'Перший лід', 'Карпатська хвиля', ice, 229),
      t(7, 'Скляний дощ', 'Зелений шум', lime, 198),
      t(8, 'Солона тінь', 'Тихий залив', teal, 224, true),
      t(9, 'Пізній потяг на південь', 'Марта Вогонь', rose, 261),
      t(10, 'Кам’яні сходи', 'Південний двір', amber, 183),
      t(11, 'Світло на шостому поверсі', 'Нічний трамвай', violet, 207, true),
      t(12, 'Холодний берег', 'Карпатська хвиля', ice, 245),
      t(13, 'Мідні дзвони', 'Південний двір', amber, 192),
      t(14, 'Останній маяк', 'Тихий залив', teal, 219),
    ],
    lists: [
      { kind: 'liked', url: 'demo:liked', title: 'Вподобані' },
      { kind: 'playlist', url: 'demo:1', title: 'Нічна дорога', art: violet },
      { kind: 'playlist', url: 'demo:2', title: 'Ранок без поспіху', art: teal },
      { kind: 'artist', url: 'demo:3', title: 'Марта Вогонь', art: rose },
      { kind: 'artist', url: 'demo:4', title: 'Південний двір', art: amber },
      { kind: 'artist', url: 'demo:5', title: 'Карпатська хвиля', art: ice },
    ],
    // Listened to: a few plays a day over the last weeks, for the history and its statistics.
    history(q = '') {
      const now = Date.now(), all = [], items = this.items;
      for (let i = 0; i < 40; i++) { const it = items[(i * 7) % items.length]; all.push({ ...it, key: 'h|' + i, index: i, when: now - i * 5.3e6 }); }
      const hit = all.filter((x) => !q || (x.title + ' ' + x.artist).toLowerCase().includes(q.toLowerCase()));
      const count = (k) => Object.values(all.reduce((m, x) => { (m[x[k]] ||= { name: x[k], artist: k === 'title' ? x.artist : null, plays: 0, min: 0, art: x.art }); m[x[k]].plays++; m[x[k]].min += x.dur / 60; return m; }, {}))
        .sort((a, b) => b.plays - a.plays).map((x) => ({ ...x, min: Math.round(x.min) }));
      return { items: hit, stats: { plays: all.length, min: Math.round(all.reduce((s, x) => s + x.dur, 0) / 60), artists: count('artist'), tracks: count('title') } };
    },
    lyrics: [[0, 'Тут буде рядок, який зараз співають'], [9000, 'А нижче, тихіше, наступний'], [18000, 'Слова йдуть разом із треком'], [27000, 'У деморежимі це лише приклад']],
  };
})();
