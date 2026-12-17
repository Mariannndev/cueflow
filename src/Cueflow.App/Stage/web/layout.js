'use strict';
// How the stage is laid out: the carousel's shape and the side the lyrics stand on.
// A column or a single cover stands at one side and the lyrics take the other; in a narrow window a column turns
// back into a row (there is no room beside it).

Object.assign(Words.uk, {
  stageLayout: 'Розташування', deckShape: 'Карусель', lyricSide: 'Текст пісні',
  decks: { row: 'У ряд', column: 'Стовпчиком збоку', single: 'Одна обкладинка', fan: 'Віяло і дуга' },
  deckSettings: { spread: 'Відстань між обкладинками', distance: 'Відстань', angle: 'Кут', bend: 'Вигин у дугу', lean: 'Нахил назад',
    swing: 'Розворот', active: 'Збільшення середньої', side: 'Розмір сусідніх', blur: 'Розмиття сусідніх', dark: 'Затемнення сусідніх' },
  deckGroups: { row: { side: 'У фокусі' }, column: { side: 'У фокусі' }, single: { side: 'У фокусі' }, fan: { side: 'У фокусі' } },
  sides: { center: 'По центру', left: 'Зліва', right: 'Справа', off: 'Вимкнено' },
});
Object.assign(Words.en, {
  stageLayout: 'Layout', deckShape: 'Carousel', lyricSide: 'Lyrics',
  decks: { row: 'In a row', column: 'A column at the side', single: 'One cover', fan: 'Fan and arc' },
  deckSettings: { spread: 'Space between covers', distance: 'Distance', angle: 'Angle', bend: 'Bend into an arc', lean: 'Lean back',
    swing: 'Swing', active: 'Middle cover size', side: 'Neighbour size', blur: 'Neighbour blur', dark: 'Neighbour darkening' },
  deckGroups: { row: { side: 'In focus' }, column: { side: 'In focus' }, single: { side: 'In focus' }, fan: { side: 'In focus' } },
  sides: { center: 'In the middle', left: 'On the left', right: 'On the right', off: 'Off' },
});

const Layout = (() => {
  const Y = { deck: 'row', side: 'center', ...stored('layout', null) };
  if (Y.deck === 'arc') Y.deck = 'fan'; // the arc is the fan bent further now
  if (!Object.hasOwn(Words.uk.decks, Y.deck)) Y.deck = 'row';
  if (!Object.hasOwn(Words.uk.sides, Y.side) || Y.side === 'off') Y.side = 'center';
  const narrow = matchMedia('(max-width: 1000px)');

  function apply() {
    const root = document.documentElement;
    let d = Y.deck, side = Y.side;
    if (narrow.matches) { if (d === 'column') d = 'row'; side = 'center'; }
    // Beside a column or one cover the lyrics need a side: the middle would put them over the covers.
    else if ((d === 'column' || d === 'single') && side === 'center') side = 'right';
    root.dataset.deck = narrow.matches && d === 'single' ? 'row' : d; // one cover in the middle: only its motion differs
    root.dataset.side = side;
    deck = d;
    layout();
    dispatchEvent(new Event('resize')); // the clock, the lyrics' size and the visualizer measure again
  }
  narrow.addEventListener('change', apply);

  function set(key, value) {
    Y[key] = value;
    store('layout', Y);
    apply();
  }
  document.addEventListener('look-render', (e) => {
    const box = e.detail;
    const f = (text, c) => { const l = el('label', 'field'); l.append(el('span', '', text), c); return l; };
    const sel = (key, names) => {
      const s = el('select');
      s.dataset.gallery = key;
      for (const [v, t] of Object.entries(names)) { const o = el('option', '', t); o.value = v; s.append(o); }
      s.value = key === 'side' && $('#lyrics').classList.contains('off') ? 'off' : Y[key];
      s.onchange = () => {
        // "Off" hides the lyrics the same way as the button above the player does; a side brings them back.
        if (key === 'side') { const on = s.value !== 'off'; showLyrics(on); store('lyrics', on); if (!on) return; }
        set(key, s.value);
      };
      return s;
    };
    const shape = sel('deck', W.decks), settings = el('div');
    function controls() {
      const key = shape.value, defs = Decks.defs[key];
      settings.replaceChildren();
      if (defs) settings.append(LookCards.sliders(W.decks[key], defs, W.deckSettings, Decks.values[key],
        change => Decks.set(key, change), W.deckGroups[key]));
    }
    shape.addEventListener('change', controls);
    controls();
    box.append(LookCards.heading('layout', W.stageLayout), f(W.deckShape, shape), settings, f(W.lyricSide, sel('side', W.sides)));
  });
  apply();
  return { get deck() { return deck; } };
})();
