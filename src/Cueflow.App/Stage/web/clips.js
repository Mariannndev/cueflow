'use strict';
// The dots above the player: one per video the app found for the song (its own ones first, then the artist's
// other videos). The lit dot is the one playing; a click plays another and the app remembers it for the song.

Object.assign(Words.uk, { clipDots: 'Кліпи цієї пісні', clipSong: 'Кліп пісні', clipArtist: 'Інше відео артиста', clipNone: 'без назви' });
Object.assign(Words.en, { clipDots: 'Videos for this song', clipSong: 'Song video', clipArtist: 'Another video by the artist', clipNone: 'untitled' });

const ClipDots = (() => {
  const box = el('div');
  box.id = 'clipdots';
  box.setAttribute('role', 'group');
  box.hidden = true;
  $('#tools').prepend(box);
  let list = [], at = null;

  function render() {
    box.setAttribute('aria-label', W.clipDots);
    box.replaceChildren(...list.map((c, i) => {
      const b = el('button', 'dot' + (c.song ? '' : ' other'));
      b.type = 'button';
      const name = c.title || W.clipNone;
      label(b, `${c.song ? W.clipSong : W.clipArtist} ${i + 1}: ${name}${c.channel ? ' · ' + c.channel : ''}`);
      b.setAttribute('aria-pressed', c.id === at);
      b.onclick = () => { if (c.id !== at) post({ cmd: 'clipPick', id: c.id }); };
      return b;
    }));
    box.hidden = list.length < 2;
  }
  document.addEventListener('stage-clipChoices', (e) => { list = e.detail.list || []; at = e.detail.at || null; render(); });
  return { render, get list() { return list; } };
})();
