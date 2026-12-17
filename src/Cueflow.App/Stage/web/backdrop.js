'use strict';
// What stands behind the stage: the song's music video, or only its cover (the video layers hidden).

const Backdrop = (() => {
  let mode = 'clip', lastSent = null;
  function apply(next) {
    mode = next && Object.hasOwn(Words.uk.backdrops, next) ? next : 'clip';
    document.documentElement.classList.toggle('no-video', mode !== 'clip');
    if (lastSent !== mode) { lastSent = mode; post({ cmd: 'backdrop', mode }); }
  }
  return { apply, get mode() { return mode; } };
})();
