'use strict';
// The island at the top of the screen: on or off, and where it sits. The app shows it while the stage is
// minimised or covered; the same switch is in the settings and on the island's own right-click menu.

Object.assign(Words.uk, {
  island: 'Острівець', islandOn: 'Показувати острівець', islandPlace: 'Місце',
  islandPlaces: { left: 'Зліва', center: 'По центру', right: 'Справа' },
});
Object.assign(Words.en, {
  island: 'Island', islandOn: 'Show the island', islandPlace: 'Place',
  islandPlaces: { left: 'Left', center: 'Center', right: 'Right' },
});

const IslandPrefs = (() => {
  let now = { on: true, place: 'center' };
  function send(change) {
    now = { ...now, ...change };
    post({ cmd: 'island', ...change });
  }
  document.addEventListener('stage-prefs', (e) => { if (e.detail.island) now = e.detail.island; });
  document.addEventListener('look-render', (e) => {
    if (!host) return; // only the app has an island
    const box = e.detail;
    const on = el('input', 'switch');
    on.type = 'checkbox';
    on.checked = now.on;
    const where = el('select');
    for (const [v, t] of Object.entries(W.islandPlaces)) {
      const o = el('option', '', t);
      o.value = v;
      where.append(o);
    }
    where.dataset.gallery = 'island';
    where.value = now.place;
    where.disabled = !now.on;
    on.onchange = () => { send({ on: on.checked }); where.disabled = !on.checked; };
    where.onchange = () => send({ place: where.value });
    const row = (text, c) => { const l = el('label', 'field'); l.append(el('span', '', text), c); return l; };
    box.append(LookCards.heading('island', W.island), row(W.islandOn, on), row(W.islandPlace, where));
  });
  return { get on() { return now.on; } };
})();
