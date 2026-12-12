'use strict';
// Vinyl record mode for the centre carousel cover, with gentle spin-up and coast-down when play/pause toggles.

const Vinyl = (() => {
  let on = false;
  let wasPlaying = document.body.classList.contains('playing');
  let coastRaf = 0;

  function spinAnimations() {
    const cover = $('.card.mid.now .cover');
    if (!cover || !cover.getAnimations) return [];
    const list = [];
    for (const a of cover.getAnimations({ subtree: true })) {
      if (a.animationName === 'vinyl-spin') list.push(a);
    }
    return list;
  }

  function stopCoast() {
    if (coastRaf) {
      cancelAnimationFrame(coastRaf);
      coastRaf = 0;
    }
    document.documentElement.classList.remove('vinyl-coast');
    for (const a of spinAnimations()) a.playbackRate = 1;
  }

  function rampSpin(playing) {
    if (coastRaf) { cancelAnimationFrame(coastRaf); coastRaf = 0; }
    if (!on || reduced.matches) { stopCoast(); return; }
    const anims = spinAnimations();
    if (!anims.length) { document.documentElement.classList.remove('vinyl-coast'); return; }

    const from = playing ? Math.min(anims[0].playbackRate || 0.15, 0.25) : Math.max(anims[0].playbackRate || 1, 0.2);
    const to = playing ? 1 : 0.04;
    const dur = playing ? 340 : 460;
    const t0 = performance.now();
    document.documentElement.classList.toggle('vinyl-coast', !playing);

    const step = (now) => {
      const p = clamp((now - t0) / dur, 0, 1);
      const ease = playing ? 1 - Math.pow(1 - p, 2) : Math.pow(1 - p, 2);
      const rate = playing ? from + (to - from) * ease : to + (from - to) * ease;
      for (const a of spinAnimations()) a.playbackRate = rate;
      if (p < 1) {
        coastRaf = requestAnimationFrame(step);
      } else {
        coastRaf = 0;
        if (!playing) document.documentElement.classList.remove('vinyl-coast');
        for (const a of spinAnimations()) a.playbackRate = 1;
      }
    };
    coastRaf = requestAnimationFrame(step);
  }

  // Watch body.playing so pausing coasts smoothly to a halt and resuming spins up.
  new MutationObserver(() => {
    const playing = document.body.classList.contains('playing');
    if (playing === wasPlaying) return;
    wasPlaying = playing;
    rampSpin(playing);
  }).observe(document.body, { attributes: true, attributeFilter: ['class'] });

  reduced.addEventListener('change', () => { if (reduced.matches) stopCoast(); });

  function apply(enabled) {
    on = !!enabled;
    document.documentElement.classList.toggle('vinyl', on);
    if (!on || reduced.matches) stopCoast();
  }

  return {
    apply,
    get active() { return on; },
  };
})();
