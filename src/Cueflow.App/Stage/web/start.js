'use strict';
// The page and the motion must both be ready. Slow loading never replays the wink.
let bootDone = (() => {
  const boot = $('#boot');
  if (!boot) return () => {};
  let ready = false, finished = reduced.matches, leaving = false;
  function leave() {
    if (!ready || !finished || leaving) return;
    leaving = true;
    bootDone = () => {};
    clearTimeout(guard);
    clearTimeout(limit);
    boot.classList.add('done');
    const fallback = setTimeout(() => boot.remove(), 450);
    boot.addEventListener('transitionend', () => { clearTimeout(fallback); boot.remove(); }, { once: true });
  }
  function endMotion() { finished = true; leave(); }
  const limit = setTimeout(endMotion, 1300);
  const guard = setTimeout(() => { ready = true; endMotion(); }, 6000);
  boot.querySelector('.o.r').addEventListener('animationend', endMotion, { once: true });
  boot.addEventListener('click', (e) => { e.stopPropagation(); endMotion(); }, { once: true });
  return () => { ready = true; if (reduced.matches || document.hidden) finished = true; leave(); };
})();
words('uk');
Look.apply();
let clockHandle, progressHandle;
function progressPulse() {
  if (S.demo && S.playing && position() >= S.dur) demoPlay((S.current + 1) % S.items.length);
  if (S.playing) tick();
}
function syncProgress() {
  const run = S.playing && !document.hidden;
  if (run && !progressHandle) progressHandle = setInterval(progressPulse, 200);
  if (!run && progressHandle) { clearInterval(progressHandle); progressHandle = 0; }
}
function visibleTimers() {
  clearInterval(clockHandle);
  syncProgress();
  if (document.hidden) return;
  clock();
  progressPulse();
  clockHandle = setInterval(clock, 1000);
}
document.addEventListener('visibilitychange', visibleTimers);
visibleTimers();
showLyrics(stored('lyrics', true));
setQueueOpen(!narrow.matches);
Library.toggle(!narrow.matches && stored('libopen', true));
narrow.addEventListener('change', () => { setQueueOpen(!narrow.matches); Library.toggle(!narrow.matches && stored('libopen', true)); });
addEventListener('resize', layout);
reduced.addEventListener('change', layout);
if (host) {
  host.addEventListener('message', (e) => receive(e.data));
  post({ cmd: 'ready' });
  if (S.tab === 'mix') post({ cmd: 'mix' });
} else {
  S.platforms = [['spotify', 'Spotify', 1], ['ytmusic', 'YouTube Music', 1], ['soundcloud', 'SoundCloud', 1], ['applemusic', 'Apple Music', 0], ['amazon', 'Amazon Music', 0], ['deezer', 'Deezer', 0]].map(([id, name, on]) => ({ id, name, on: !!on, lib: !!on }));
  startDemo();
  bootDone();
  $('[data-act=exit]').hidden = true;
}
