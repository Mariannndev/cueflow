'use strict';
// Player looks: lets the owner pick how the dock and player bar are styled.

Object.assign(Words.uk, {
  playerSection: 'Плеєр', playerLook: 'Вигляд',
  playerLooks: {
    frost: 'Скло',
    pill: 'Капсула',
    bar: 'Смуга внизу',
    card: 'Велика картка',
    minimal: 'Мінімалізм',
    neon: 'Неон',
  },
});
Object.assign(Words.en, {
  playerSection: 'Player', playerLook: 'Look',
  playerLooks: {
    frost: 'Glass',
    pill: 'Slim capsule',
    bar: 'Bottom bar',
    card: 'Large card',
    minimal: 'Minimal',
    neon: 'Neon',
  },
});

const PlayerLook = (() => {
  const saved = stored('player', null);
  const P = { look: typeof saved?.look === 'string' && Object.hasOwn(Words.uk.playerLooks, saved.look) ? saved.look : 'frost' };

  function apply() {
    document.documentElement.dataset.player = P.look;
    dispatchEvent(new Event('resize')); // the clock and lyrics measure against the new dock box
  }

  function set(look) {
    if (!Object.hasOwn(Words.uk.playerLooks, look)) look = 'frost';
    P.look = look;
    store('player', { look: P.look });
    apply();
  }

  document.addEventListener('look-render', (e) => {
    const box = e.detail;
    const s = el('select');
    for (const [v, t] of Object.entries(W.playerLooks)) {
      const o = el('option', '', t);
      o.value = v;
      s.append(o);
    }
    s.dataset.gallery = 'player';
    s.value = P.look;
    s.onchange = () => set(s.value);
    const l = el('label', 'field');
    l.append(el('span', '', W.playerLook), s);
    box.append(LookCards.heading('player', W.playerSection), l);
  });

  apply();
  return { get look() { return P.look; }, set };
})();
