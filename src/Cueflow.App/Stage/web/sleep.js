// The sleep timer's little panel.
const Sleep = (() => {
  const box = $('#sleep');
  const CHOICES = [0, 15, 30, 45, 60, 90, -1];
  let left = null, chosen = 0;

  function paint() {
    const note = box.querySelector('.note');
    if (!note) return;
    note.textContent = left === null ? W.sleepOff : left < 0 ? W.sleepAtEnd : `${W.sleepLeft} ${fmt(left)}`;
    for (const b of box.querySelectorAll('.pill')) b.classList.toggle('main', Number(b.dataset.min) === (left === null ? 0 : chosen));
  }

  function draw() {
    const chips = el('div', 'chips');
    for (const min of CHOICES) {
      const b = el('button', 'pill', min === 0 ? W.fxNames.off : min < 0 ? W.sleepEnd : `${min} ${W.sleepMin}`);
      b.dataset.min = min;
      b.onclick = () => { chosen = min; post({ cmd: 'sleep', minutes: min }); };
      chips.append(b);
    }
    const night = el('img', 'night'); // a pixel-art still
    night.src = 'sleep-night.webp'; night.alt = ''; night.width = 272; night.height = 112;
    box.replaceChildren(el('h3', '', W.sleep), night, chips, el('p', 'note'));
    paint();
  }

  return {
    get open() { return !box.hidden; },
    toggle(on = box.hidden) {
      if (on) { Look.close(); Fx.close(); draw(); post({ cmd: 'sleep' }); }
      box.hidden = !on;
      $('[data-act=sleep]').setAttribute('aria-expanded', on);
    },
    close() { this.toggle(false); },
    state(value, choice = chosen) {
      left = value; chosen = choice;
      $('[data-act=sleep]').classList.toggle('on', left !== null);
      if (!box.hidden) paint();
    },
  };
})();
