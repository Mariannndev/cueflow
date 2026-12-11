'use strict';
const bootAt = performance.now();
let bootGone = false;
function bootDone() {
  if (bootGone) return;
  bootGone = true;
  if (!$('#boot')) return;
  setTimeout(() => { const b = $('#boot'); if (!b) return; b.classList.add('done'); setTimeout(() => b.remove(), 700); }, Math.max(0, 1400 - (performance.now() - bootAt)));
}
setTimeout(bootDone, 8000);
words('uk');
Look.apply();
setInterval(clock, 1000);
setInterval(() => {
  if (S.demo && S.playing && position() >= S.dur) demoPlay((S.current + 1) % S.items.length);
  if (S.playing) tick();
}, 200);
showLyrics(stored('lyrics', true));
setQueueOpen(!narrow.matches);
Library.toggle(!narrow.matches && stored('libopen', true));
narrow.addEventListener('change', () => { setQueueOpen(!narrow.matches); Library.toggle(!narrow.matches && stored('libopen', true)); });
addEventListener('resize', layout);
reduced.addEventListener('change', layout);
if (host) {
  host.addEventListener('message', (e) => receive(e.data));
  post({ cmd: 'ready' });
} else {
  S.platforms = [['spotify', 'Spotify', 1], ['ytmusic', 'YouTube Music', 1], ['soundcloud', 'SoundCloud', 1], ['applemusic', 'Apple Music', 0], ['amazon', 'Amazon Music', 0], ['deezer', 'Deezer', 0]].map(([id, name, on]) => ({ id, name, on: !!on, lib: !!on }));
  startDemo();
  bootDone();
  $('[data-act=exit]').hidden = true;
}
