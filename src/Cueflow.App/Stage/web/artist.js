'use strict';
// Artist mode: the whole stage about one artist. Their photo is the background and gives the colours, a tag at the
// top says whose stage it is (a click opens their card, the cross leaves). The app plays their popular songs and,
// for a song without a video, one of their other videos; it ends the mode when someone else's song starts.

Object.assign(Words.uk, { artistMode: 'Режим артиста', artistModeLeave: 'Вийти з режиму артиста' });
Object.assign(Words.en, { artistMode: 'Artist mode', artistModeLeave: 'Leave artist mode' });

const ArtistMode = (() => {
  const photo = el('div');
  photo.id = 'artistbg';
  $$('#bg .art')[1].after(photo); // over the cover, under the videos and the scenes
  const tag = el('div');
  tag.id = 'artisttag';
  tag.hidden = true;
  $('#stage').append(tag);
  let now = null;

  function set(m) {
    const on = !!m?.on;
    now = on ? m : null;
    document.documentElement.classList.toggle('artistmode', on);
    tag.hidden = !on;
    if (!on) {
      photo.classList.toggle('on', false);
      artistAccent = null;
      setAccent(coverAccent);
      return;
    }
    const pic = m.banner || m.image;
    photo.classList.toggle('face', !m.banner);
    if (pic) {
      const img = new Image();
      img.src = pic;
      img.decode().then(() => {
        if (now !== m) return;
        photo.style.backgroundImage = `url("${pic}")`;
        photo.classList.add('on');
        const c = accentOf(img);
        artistAccent = c === NEUTRAL ? null : c; // a grey photo (or one that will not be read) keeps the cover's colour
        setAccent(coverAccent);
      }).catch(() => { });
    }
    const face = el('span', 'face');
    if (m.image) face.style.backgroundImage = `url("${m.image}")`;
    const who = el('button', 'who');
    who.type = 'button';
    who.append(face, el('span', 'what', W.artistMode), el('b', '', m.name));
    who.onclick = () => Artist.show(m.name, m.source, m.url);
    const leave = el('button', 'icon');
    leave.type = 'button';
    leave.append(icon('i-exit'));
    label(leave, W.artistModeLeave);
    leave.onclick = () => { if (host) post({ cmd: 'artistMode', on: false }); else set(null); };
    tag.replaceChildren(who, leave);
  }

  // The artist's card gets the way in.
  document.addEventListener('artist-render', (e) => {
    const { bar, m } = e.detail;
    if (m.loading || !m.popular?.length) return;
    bar.prepend(pill(W.artistMode, 'i-mic', () => {
      if (host) post({ cmd: 'artistMode', on: true });
      else set({ on: true, name: m.name, source: m.source, url: m.url, image: m.image, banner: m.banner });
      Artist.close();
    }));
  });
  document.addEventListener('stage-artistMode', (e) => set(e.detail));
  return { get on() { return !!now; } };
})();
