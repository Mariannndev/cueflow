'use strict';
// Everything that is a list of tracks: the three queues, the library, own playlists, artists' cards, and dragging between them.

// ---------- long lists: only the rows in view exist ----------
const ROW = 52;
function VList(ul, playing) {
  const above = el('li', 'gap'), below = el('li', 'gap'), shown = new Map();
  const rail = el('div', 'rail'), view = el('i', 'view'), mark = el('button', 'mark');
  mark.type = 'button';
  rail.hidden = true;
  rail.append(view, mark);
  ul.parentElement.append(rail);
  let items = [], make = null, frame = 0, rframe = 0;
  function draw() {
    const at = above.offsetTop;
    const a = clamp(Math.floor((ul.scrollTop - at) / ROW) - 8, 0, items.length), b = clamp(Math.ceil((ul.scrollTop + ul.clientHeight - at) / ROW) + 8, a, items.length);
    for (const [i, li] of shown) if (i < a || i >= b) { li.remove(); shown.delete(i); }
    above.style.height = a * ROW + 'px';
    below.style.height = (items.length - b) * ROW + 'px';
    for (let i = b - 1, ref = below; i >= a; i--) {
      let li = shown.get(i);
      if (!li) { li = make(items[i], i); shown.set(i, li); ul.insertBefore(li, ref); }
      ref = li;
    }
  }
  function sync() {
    const idx = playing ? playing() : -1;
    const h = ul.clientHeight, sh = ul.scrollHeight;
    if (above.parentNode !== ul || idx < 0 || idx >= items.length || h <= 0 || sh <= h + 2) {
      rail.hidden = true;
      return;
    }
    rail.hidden = false;
    const rh = rail.clientHeight || h;
    const vh = clamp((h / sh) * rh, 18, rh);
    const vt = sh > h ? (ul.scrollTop / (sh - h)) * (rh - vh) : 0;
    view.style.height = vh.toFixed(1) + 'px';
    view.style.transform = `translateY(${vt.toFixed(1)}px)`;
    const li = shown.get(idx);
    const mid = li ? li.offsetTop + li.offsetHeight / 2 : above.offsetTop + idx * ROW + 24;
    mark.style.top = clamp((mid / sh) * rh, 5, rh - 5).toFixed(1) + 'px';
    label(mark, W.toNow);
  }
  const askSync = () => { rframe ||= requestAnimationFrame(() => { rframe = 0; sync(); }); };
  mark.onclick = () => {
    const idx = playing ? playing() : -1;
    if (idx < 0 || idx >= items.length) return;
    const li = shown.get(idx);
    const mid = li ? li.offsetTop + li.offsetHeight / 2 : above.offsetTop + idx * ROW + 24;
    const to = clamp(mid - ul.clientHeight / 2, 0, Math.max(0, ul.scrollHeight - ul.clientHeight));
    ul.scrollTo({ top: to, behavior: reduced.matches ? 'auto' : 'smooth' });
  };
  ul.addEventListener('scroll', () => { frame ||= requestAnimationFrame(() => { frame = 0; if (above.parentNode === ul) draw(); sync(); }); }, { passive: true });
  addEventListener('resize', () => { if (above.parentNode === ul) draw(); sync(); });
  if (typeof ResizeObserver === 'function') new ResizeObserver(askSync).observe(ul);
  return {
    set(list, build, head = [], foot = []) {
      const top = ul.scrollTop;
      items = list;
      make = build;
      shown.clear();
      above.style.height = '0px';
      below.style.height = items.length * ROW + 'px';
      ul.replaceChildren(...head, above, below, ...foot);
      ul.scrollTop = top;
      draw();
      sync();
    },
    top: (i) => above.offsetTop + i * ROW,
    // The gap between two rows that is nearest to a point of the screen.
    gapAt: (y) => clamp(Math.round((y - ul.getBoundingClientRect().top + ul.scrollTop - above.offsetTop) / ROW), 0, items.length),
    reveal(i) {
      const t = above.offsetTop + i * ROW;
      if (t < ul.scrollTop || t + ROW > ul.scrollTop + ul.clientHeight - 30) ul.scrollTo({ top: Math.max(0, t - ROW), behavior: reduced.matches ? 'auto' : 'smooth' });
    },
    node: (i) => shown.get(i),
    each(f) { for (const [i, li] of shown) f(li, i); },
    sync,
  };
}

// ---------- one row, the same in every list ----------
const names = (artist) => (artist || '').split(/,\s+/).filter(Boolean);
function who(artist) {
  const s = el('span');
  names(artist).forEach((n, i) => { if (i) s.append(', '); const a = el('a', 'who', n); a.dataset.who = n; s.append(a); });
  return s;
}
function trackRow(item, play, ref, extra = []) {
  const li = el('li', 'row'), pick = el('button', 'pick'), th = el('div', 'thumb'), t = el('div', 't');
  li.dataset.key = item.key;
  th.append(picture(item));
  if (item.service && (ref.from === 'search' || ref.fromQ === 'mix')) th.append(badge(item.service));
  const head = el('div', 'title');
  head.append(el('b', '', item.title));
  if (item.explicit) head.append(explicitBadge());
  t.append(head, who(item.artist));
  pick.append(th, t);
  pick.onclick = (e) => { const w = e.target.closest('.who'); if (w) Artist.open(w.dataset.who, ref); else play(); };
  li.append(pick, ...extra);
  Drag.arm(li, item, ref);
  return li;
}
function plus(item, add) {
  const b = el('button', 'icon add');
  b.append(icon('i-plus'));
  label(b, `${W.add}: ${item.title}`);
  b.setAttribute('aria-haspopup', 'menu');
  b.onclick = (e) => { e.stopPropagation(); AddMenu.open(b, add); };
  return b;
}
// "Play next" or "Add to the end of the queue" (both before what the queue picks by itself).
const AddMenu = (() => {
  const m = el('div', 'addmenu');
  m.setAttribute('role', 'menu');
  m.hidden = true;
  document.body.append(m);
  let pick = null;
  const item = (text, where, ic) => {
    const b = el('button', 'addopt');
    b.setAttribute('role', 'menuitem');
    b.append(icon(ic), el('span', '', text));
    b.onclick = (e) => { e.stopPropagation(); const add = pick; close(); add?.(where); };
    return b;
  };
  const close = () => { m.hidden = true; pick = null; };
  addEventListener('pointerdown', (e) => { if (!m.hidden && !m.contains(e.target)) close(); }, true);
  addEventListener('keydown', (e) => { if (e.key === 'Escape' && !m.hidden) { e.stopPropagation(); close(); } }, true);
  return {
    open(anchor, add) {
      pick = add;
      if (S.tab === 'mix') m.replaceChildren(item(W.addMine, 'end', 'i-queueadd'));
      else m.replaceChildren(item(W.playNext, 'next', 'i-next'), item(W.addEnd, 'end', 'i-plus'));
      m.hidden = false;
      const r = anchor.getBoundingClientRect(), w = m.offsetWidth, h = m.offsetHeight;
      m.style.left = clamp(r.right - w, 8, innerWidth - w - 8) + 'px';
      m.style.top = (r.bottom + 6 + h > innerHeight ? r.top - h - 6 : r.bottom + 6) + 'px';
      $('button', m).focus();
    },
  };
})();
function iconButton(id, text, click, cls = 'icon') {
  const b = el('button', cls);
  b.append(icon(id));
  label(b, text);
  b.onclick = click;
  return b;
}
function pill(text, id, click) {
  const b = el('button', 'pill', text);
  if (id) b.prepend(icon(id));
  b.onclick = click;
  return b;
}

// ---------- queues ----------
Object.assign(Words.uk, { mix: 'Мікс', mixTitle: 'Усі вподобані', mixConnect: 'Підключити сервіс', mixEmpty: 'Уподобай трек у Spotify, SoundCloud або YouTube Music, і він з’явиться тут.' });
Object.assign(Words.en, { mix: 'Mix', mixTitle: 'All liked songs', mixConnect: 'Connect a service', mixEmpty: 'Like a song on Spotify, SoundCloud or YouTube Music to see it here.' });
let mixStatus = { loading: true };
function mixBar(T) {
  const bar = $('#mixbar'), play = $('#mixplay'), shuffle = $('#remix');
  bar.hidden = S.tab !== 'mix';
  if (bar.hidden) return;
  const n = T.items.length;
  const at = S.queueId === 'mix' && T.items[T.current] ? T.current : -1; // where the mix stands, if it is the one playing
  const on = at >= 0 && !!S.track, action = !on ? W.playall : S.playing ? W.pause : W.play;
  $('use', play).setAttribute('href', on && S.playing ? '#i-pause' : '#i-play');
  $('#mixinfo').textContent = W.mixTitle + (n ? ' · ' + n : '') + (mixStatus.loading ? ' …' : '');
  play.disabled = !n;
  shuffle.disabled = n < 2;
  label(play, action);
  label(shuffle, W.shuffle);
  play.onclick = () => { if (at >= 0) playIndex(at); else if (n) playRow('mix', T.items[0].key); }; // pauses and goes on, not back to the first track
  shuffle.onclick = () => post({ cmd: 'mix', action: 'shuffle' });
}
function queueEmpty() {
  if (S.tab !== 'mix') {
    const row = el('li', 'empty', S.tab === 'mine' ? W.emptyMine : W.empty);
    row.prepend(EmptyDeck());
    return row;
  }
  const row = mixStatus.loading ? loadingRow() : el('li', 'empty', W.mixEmpty);
  if (mixStatus.connected === 0) row.append(pill(W.mixConnect, 'i-plus', () => $('#platbtn').click()));
  return row;
}
S.tabs = { auto: { items: [], current: -1, editable: true, kind: 'queue' }, mine: { items: [], current: -1, editable: true, kind: 'queue' } };
S.queueId = 'auto';
S.tabs.mix = { items: [], current: -1, editable: false, kind: 'queue' };
S.tab = ['mine','mix'].includes(stored('tab')) ? stored('tab') : 'auto';
const shownTab = () => S.tabs[S.tab];
const rows = VList($('#rows'), () => {
  const T = shownTab();
  return S.tab === S.queueId && T.current >= 0 && T.current < T.items.length ? T.current : -1;
});
// In the automatic queue only what is still to come can be rearranged; the own one goes round.
const firstFree = (q) => (q === 'mine' ? 0 : S.tabs[q].current + 1);

function queueRow(item, i) {
  const q = S.tab, T = shownTab(), now = i === T.current && q === S.queueId, d = el('span', 'd');
  const li = trackRow(item, () => playRow(q, li.dataset.key), { from: 'queue', fromQ: q, index: i, key: item.key });
  if (now) {
    li.classList.add('now');
    $('.pick', li).setAttribute('aria-current', 'true');
    d.classList.add('eq');
    d.append(el('i'), el('i'), el('i'));
  } else {
    if (q === 'auto' && i < T.current) li.classList.add('past');
    d.textContent = item.dur ? fmt(item.dur) : '';
    if (item.manual) { li.classList.add('manual'); li.title = W.byHand; }
    else if (i > T.current && T.items[i - 1]?.manual) li.classList.add('autostart');
  }
  $('.pick', li).append(d);
  if (!T.editable) return li;
  if (!now) li.append(iconButton('i-exit', `${W.remove}: ${item.title}`, () => removeRow(q, li.dataset.key), 'icon del'));
  if (i >= firstFree(q) && !(now && q === 'auto')) {
    li.classList.add('movable');
    const g = el('button', 'grip');
    g.append(icon('i-grip'));
    label(g, W.move);
    li.append(g);
  }
  return li;
}
function fade() {
  const o = $('#rows');
  o.classList.toggle('more', o.scrollHeight - o.clientHeight - o.scrollTop > 6);
}
function renderQueue() {
  const T = shownTab(), a = document.activeElement, held = a?.closest?.('#rows .row')?.dataset.key, onGrip = a?.classList?.contains('grip');
  mixBar(T);
  Motion.rows(() => rows.set(T.items, queueRow, [], T.items.length ? [] : [queueEmpty()]));
  for (const b of $$('#qtabs button')) {
    b.setAttribute('aria-selected', b.dataset.tab === S.tab);
    b.classList.toggle('live', b.dataset.tab === S.queueId && !!S.track);
  }
  $('#qnote').textContent = S.tab === 'mix' ? '' : T.kind === 'history' ? W.history : T.items.length || '';
  $('#qundo').hidden = !host || S.tab === 'mix';
  label($('#qundo'), W.undo + ' (Ctrl+Z)');
  $('#qundo').title = W.undo + ' (Ctrl+Z)';
  $('#qsave').hidden = S.tab !== 'mine' || !T.items.length;
  $('#qclear').hidden = S.tab !== 'mine' || !T.items.length;
  if (held) rows.each((li) => { if (li.dataset.key === held) ((onGrip && $('.grip', li)) || $('.pick', li)).focus({ preventScroll: true }); });
  fade();
}
function showTab(id) {
  if (S.tab === id) return;
  S.tab = id;
  store('tab', id);
  if (id === 'mix' && host) post({ cmd: 'mix' });
  $('#rows').scrollTop = 0;
  renderQueue();
  showCurrentRow();
}
for (const b of $$('#qtabs button')) b.onclick = () => showTab(b.dataset.tab);
function showCurrentRow() { if (S.tab === S.queueId && S.current >= 0) rows.reveal(S.current); }
function playRow(q, key) {
  const i = S.tabs[q].items.findIndex((x) => x.key === key);
  if (q === S.queueId) { playIndex(i); return; }
  if (S.demo && q !== 'mix') { applyQueue({ id: q, ...S.tabs[q], current: i }); demoPlay(i); return; }
  followNext = true;
  post({ cmd: 'play', q, index: i, key });
}
// The page shows a change at once; Cueflow then sends how the queue really stands.
function changed(q) {
  if (q === S.queueId) { S.current = S.tabs[q].current; layout(); glide(focusIndex()); }
  if (q === S.tab) renderQueue();
}
function move(q, from, to) {
  const T = S.tabs[q];
  if (from === to || from < 0 || to < firstFree(q) || to >= T.items.length) return;
  T.items.splice(to, 0, T.items.splice(from, 1)[0]);
  if (T.current === from) T.current = to; else if (from < T.current && to >= T.current) T.current--; else if (from > T.current && to <= T.current) T.current++;
  if (!S.demo) post({ cmd: 'move', q, from, to });
  changed(q);
}
function removeRow(q, key) {
  const T = S.tabs[q], i = T.items.findIndex((x) => x.key === key);
  if (i < 0) return;
  T.items.splice(i, 1);
  if (i < T.current) T.current--;
  if (!S.demo) post({ cmd: 'remove', q, index: i });
  changed(q);
}
let copies = 0;
function insert(q, item, ref, at) {
  const T = S.tabs[q];
  if (host) { post({ cmd: 'insert', q, at: T.editable && T.kind !== 'history' ? at : -1, ...ref }); return; }
  T.items.splice(at, 0, { ...item, key: `${item.key}+${++copies}` });
  if (at <= T.current) T.current++;
  changed(q);
}
// "+": behind the current track of the automatic queue, or at the end of the own one if that is open.
function addTrack(item, message, where = 'end') {
  if (host) { post({ ...message, q: S.tab === 'mix' ? 'mine' : S.tab, where }); return; }
  const T = shownTab();
  let at = T.current + 1;
  if (S.tab === 'mine') at = T.items.length;
  else if (where !== 'next') while (T.items[at]?.manual) at++;
  insert(S.tab, { ...item, manual: S.tab !== 'mine' }, {}, at);
  toast(W.added, () => { const i = T.items.findIndex((x) => x.key === item.key); if (i >= 0) removeRow(S.tab, item.key); });
}
$('#qundo').onclick = () => S.tab !== 'mix' && post({ cmd: 'undoQueue', q: S.tab });
document.addEventListener('keydown', (e) => {
  if (e.defaultPrevented || !e.ctrlKey || e.shiftKey || e.code !== 'KeyZ' || S.tab === 'mix' || !host ||
      e.target.closest('input, textarea, select, [contenteditable]') || !$('#queue').classList.contains('open')) return;
  e.preventDefault();
  $('#qundo').click();
});
$('#qclear').onclick = () => {
  if (S.demo) { S.tabs.mine.items = []; S.tabs.mine.current = -1; renderQueue(); } else post({ cmd: 'clear', q: 'mine' });
};

function setQueueOpen(on) {
  $('#queue').classList.toggle('open', on);
  $('#qbtn').classList.toggle('on', on);
  $('#qbtn').setAttribute('aria-expanded', on);
}
function toggleQueue(on = !$('#queue').classList.contains('open')) {
  if (on && narrow.matches) Library.toggle(false);
  setQueueOpen(on);
  if (on) { renderQueue(); showCurrentRow(); }
  if (narrow.matches) $(on ? '#queue header .only-narrow' : '#qbtn').focus({ preventScroll: true });
}
$('#rows').addEventListener('scroll', fade, { passive: true });

// ---------- take a track anywhere and carry it across the screen ----------
const Drag = (() => {
  const ghost = $('#ghost'), line = $('#dropline');
  let d = null, frame = 0, tabTimer = 0;
  function arm(li, item, ref) {
    li.addEventListener('pointerdown', (e) => {
      if (e.button || e.target.closest('.icon')) return;
      if (e.pointerType === 'touch' && !e.target.closest('.grip')) return; // a finger on the row scrolls the list
      if (ref.from === 'queue' && !S.tabs[ref.fromQ].editable) return;
      if (e.target.closest('.grip')) e.preventDefault();
      d = { item, ref, li, x: e.clientX, y: e.clientY, x0: e.clientX, y0: e.clientY, id: e.pointerId, live: false, to: null };
    });
    li.addEventListener('dragstart', (e) => e.preventDefault());
  }
  function start() {
    d.live = true;
    ghost.replaceChildren(picture(d.item), el('b', '', d.item.title));
    ghost.hidden = false;
    document.body.classList.add('dragging');
    d.li.classList.add('taken');
    try { $('#stage').setPointerCapture(d.id); } catch { /* the pointer is gone already */ }
    if (d.ref.from !== 'queue') {
      if (narrow.matches) { Library.toggle(false); closeSearch(); Artist.close(); }
      setQueueOpen(true);
      renderQueue();
    }
    frame = requestAnimationFrame(loop);
  }
  const inside = (e, x, y) => { const b = e.getBoundingClientRect(); return b.width > 0 && x >= b.left && x <= b.right && y >= b.top && y <= b.bottom; };
  function aim() {
    const { x, y } = d, tile = $$('#tiles .tile[data-id]').find((t) => inside(t, x, y));
    if (tile) return { tile };
    if ($$('#artist:not([hidden]), #search:not([hidden]), .modal:not([hidden]), #look:not([hidden])').some((e) => inside(e, x, y))) return null;
    if (inside($('#tiles'), x, y) || inside($('#tileshead'), x, y)) return null;
    const tab = $$('#qtabs button').find((b) => inside(b, x, y));
    if (tab && tab.dataset.tab !== S.tab) { tabTimer ||= setTimeout(() => { tabTimer = 0; if (d?.live) showTab(tab.dataset.tab); }, 350); return { tab }; }
    clearTimeout(tabTimer);
    tabTimer = 0;
    const own = Library.own();
    if (own && $('#library').classList.contains('open') && inside($('#library'), x, y)) return { own, ul: $('#liblist'), list: Library.rows, at: Library.rows.gapAt(y) };
    if (S.tab !== 'mix' && $('#queue').classList.contains('open') && inside($('#queue'), x, y)) return { q: S.tab, ul: $('#rows'), list: rows, at: clamp(rows.gapAt(y), firstFree(S.tab), shownTab().items.length) };
    return null;
  }
  function loop() {
    if (!d?.live) return;
    ghost.style.transform = `translate(${d.x + 14}px, ${d.y + 10}px)`;
    const to = d.to = aim();
    if (to?.ul) { // near the edge of the list it scrolls on
      const b = to.ul.getBoundingClientRect();
      if (d.y < b.top + 30) to.ul.scrollTop -= 7; else if (d.y > b.bottom - 30 && d.y < b.bottom + 30) to.ul.scrollTop += 7;
      const top = b.top + to.list.top(to.at) - to.ul.scrollTop - 3;
      line.hidden = top < b.top - 8 || top > b.bottom + 4;
      Object.assign(line.style, { left: b.left + 4 + 'px', width: b.width - 8 + 'px', top: top + 'px' });
    } else line.hidden = true;
    for (const t of $$('#tiles .tile')) t.classList.toggle('over', t === to?.tile);
    $('#queue').classList.toggle('over', !!to?.q);
    frame = requestAnimationFrame(loop);
  }
  function finish(drop) {
    if (!d) return;
    const g = d;
    d = null;
    cancelAnimationFrame(frame);
    clearTimeout(tabTimer);
    tabTimer = 0;
    if (!g.live) return;
    ghost.hidden = line.hidden = true;
    document.body.classList.remove('dragging');
    $('#queue').classList.remove('over');
    for (const t of $$('#tiles .tile')) t.classList.remove('over');
    g.li.classList.remove('taken');
    const eat = (e) => { e.stopPropagation(); e.preventDefault(); }; // letting go is not a press
    addEventListener('click', eat, { capture: true, once: true });
    setTimeout(() => removeEventListener('click', eat, { capture: true }), 60);
    const to = drop ? g.to : null, ref = g.ref;
    if (!to) return;
    if (to.q) {
      if (ref.from === 'queue' && ref.fromQ === to.q) {
        const from = S.tabs[to.q].items.findIndex((x) => x.key === ref.key); // the list may have changed under the drag
        Motion.dropped(ref.key);
        if (from >= firstFree(to.q)) move(to.q, from, to.at > from ? to.at - 1 : to.at);
        else if (from >= 0) insert(to.q, g.item, { ...ref, index: from }, to.at); // a played one once more
      } else insert(to.q, g.item, ref, to.at);
    } else if (to.tile) Own.add(to.tile.dataset.id, g.item, ref);
    else if (to.own) {
      if (ref.from === 'lib' && ref.url === to.own.url) Own.move(to.own, ref.index, to.at > ref.index ? to.at - 1 : to.at);
      else Own.add(to.own.id, g.item, ref, to.at);
    }
  }
  addEventListener('pointermove', (e) => {
    if (!d || e.pointerId !== d.id) return;
    d.x = e.clientX;
    d.y = e.clientY;
    if (!d.live && Math.hypot(d.x - d.x0, d.y - d.y0) > 7) start();
  });
  addEventListener('pointerup', (e) => { if (d && e.pointerId === d.id) { if (d.live) { d.x = e.clientX; d.y = e.clientY; d.to = aim(); } finish(true); } });
  addEventListener('pointercancel', () => finish(false));
  addEventListener('keydown', (e) => { if (e.key === 'Escape' && d?.live) { e.stopPropagation(); finish(false); } }, true);
  return { arm, get on() { return !!d?.live; } };
})();

// ---------- library: your playlists, liked tracks and artists ----------
const Library = (() => {
  const box = $('#library'), ul = $('#liblist');
  let source = null, list = null; // which service; which of its lists is open (null: the overview)
  const data = new Map(); // source → { signedIn, loading, lists }, list url → { loading, items }
  const view = VList(ul, () => (list && S.track ? (data.get(list.url)?.items || []).findIndex((t) => same(t, S.track)) : -1));
  let topOfOverview = 0;

  const line = (item, click) => {
    const li = el('li', 'row'), p = el('button', 'pick'), th = el('div', 'thumb'), t = el('div', 't');
    th.append(item.icon ? icon(item.icon) : item.kind === 'liked' ? icon('i-hearted') : picture(item));
    if (item.icon) th.classList.add('liked', 'plain'); else if (item.kind === 'liked' || item.kind === 'artist') th.classList.add(item.kind);
    t.append(el('b', '', item.title));
    p.append(th, t);
    p.onclick = click;
    li.append(p);
    return li;
  };
  const note = (text) => el('li', 'empty', text);

  function overview() {
    const d = data.get(source), out = [], me = S.platforms.find((p) => p.id === source);
    if (d && d.signedIn === false) {
      const li = note(W.signedOut);
      li.append(pill(W.signin, null, () => post({ cmd: 'signin', id: source })));
      return [li];
    }
    if (me && source !== 'local') out.push(line({ icon: 'i-globe', title: W.recommend(me.name) }, () => Site.open(source)));
    for (const [kind, title] of [['liked', null], ['mix', W.mixes], ['playlist', W.playlists], ['artist', W.artists]]) {
      const some = (d?.lists || []).filter((x) => x.kind === kind);
      if (title && some.length) out.push(el('li', 'head', title));
      out.push(...some.map((x) => line(x, () => (x.kind === 'artist' && source !== 'local' ? Artist.show(x.title, source, x.url) : open(x)))));
    }
    if (!d || d.loading) out.push(loadingRow());
    return out;
  }
  function trackLine(t, i) {
    const ref = { from: 'lib', url: list.url, key: t.key, index: i }, url = list.url, mine = list.kind === 'own' ? list : null;
    const li = trackRow(t, () => play(url, t), ref, [plus(t, (where) => addTrack(t, { cmd: 'libAdd', url, key: t.key }, where))]);
    if (mine) li.append(iconButton('i-exit', `${W.remove}: ${t.title}`, () => Own.remove(mine, i), 'icon del'));
    li.classList.toggle('now', !!S.track && same(t, S.track));
    return li;
  }
  function tracks() {
    const d = data.get(list.url), items = d?.items || [], head = [], foot = [], url = list.url, x = list;
    if (items.length || list.kind === 'own') {
      const li = el('li', 'all');
      if (items.length) {
        li.append(pill(W.playall, 'i-play', () => play(url, items[0])));
        li.append(iconButton('i-shuffle', W.shuffleList, () => { followNext = true; if (host) post({ cmd: 'libShuffle', url }); else { act.shuffle(true); play(url, items[Math.floor(Math.random() * items.length)]); } }));
        li.append(iconButton('i-queueadd', W.allToMine, () => { if (host) post({ cmd: 'libToMine', url }); else for (const t of items) insert('mine', t, {}, S.tabs.mine.items.length); }));
      }
      if (list.kind === 'own') li.append(iconButton('i-edit', W.edit, () => Own.edit(x)));
      head.push(li);
    }
    if (!d || d.loading) foot.push(items.length ? note(`${W.loading} ${items.length}`) : loadingRow()); else if (!items.length) foot.push(note(list.kind === 'own' ? W.ownEmpty : W.libempty));
    view.set(items, trackLine, head, foot);
  }
  function play(url, t) {
    followNext = true;
    if (host) { post({ cmd: 'libPlay', url, key: t.key }); return; }
    const items = data.get(url).items.map((x) => ({ ...x }));
    applyQueue({ id: 'auto', items, current: 0, editable: true, kind: 'queue' });
    demoPlay(Math.max(0, items.findIndex((x) => x.key === t.key)));
  }
  function render() {
    const top = ul.scrollTop;
    $('h2', box).textContent = list ? list.title : W.library;
    $('#libnote').textContent = list ? data.get(list.url)?.items?.length || '' : '';
    $('#libback').hidden = !list;
    $('#libtabs').hidden = !!list;
    if (list) tracks(); else { ul.replaceChildren(...overview()); view.sync(); }
    ul.scrollTop = top;
  }
  function open(x) {
    if (!list) topOfOverview = ul.scrollTop;
    list = x;
    if (host) { data.delete(x.url); post({ cmd: 'libOpen', source, url: x.url }); } else data.set(x.url, { items: x.kind === 'own' ? x.items : Demo.items });
    toggle(true);
    ul.scrollTop = 0;
    render();
    ul.scrollTop = 0;
    $('#libback').focus({ preventScroll: true });
  }
  function back() {
    list = null;
    if (host) post({ cmd: 'libClose' });
    render();
    ul.scrollTop = topOfOverview;
    $('#liblist .pick')?.focus({ preventScroll: true });
  }
  function tabs() {
    const mine = S.platforms.filter((p) => p.lib);
    if (!source && mine.length) source = stored('lib', null) ?? (mine.find((p) => p.id === S.service) || mine.find((p) => p.on) || mine[0]).id;
    $('#libtabs').replaceChildren(...mine.map((p) => {
      const b = el('button', 'tab');
      b.append(badge(p.id));
      b.setAttribute('aria-pressed', p.id === source);
      label(b, p.name);
      b.onclick = () => pick(p.id);
      return b;
    }));
    if (source && !data.has(source) && box.classList.contains('open') && !list) pick(source);
  }
  function pick(id) {
    source = id;
    list = null;
    store('lib', id);
    if (!data.has(id)) data.set(id, { loading: true, lists: [] });
    if (host) post({ cmd: 'lib', source: id }); else data.set(id, { lists: Demo.lists });
    tabs();
    ul.scrollTop = 0;
    render();
  }
  function toggle(on = !box.classList.contains('open')) {
    box.classList.toggle('open', on);
    document.documentElement.classList.toggle('lib', on);
    $('#libbtn').classList.toggle('on', on);
    $('#libbtn').setAttribute('aria-expanded', on);
    if (!narrow.matches) store('libopen', on);
    if (on && narrow.matches) setQueueOpen(false);
    if (on) tabs();
    view.sync();
  }
  $('#libback').onclick = back;
  return {
    toggle, tabs, open, back, render, rows: view,
    own: () => (list?.kind === 'own' ? list : null),
    show(id) { toggle(true); pick(S.platforms.find((p) => p.id === id)?.lib ? id : source); },
    words() { $('#library').setAttribute('aria-label', W.library); label($('#libback'), W.back); render(); },
    lists(m) { data.set(m.source, m); if (m.source === source && !list) render(); },
    items(m) {
      const old = data.get(m.url);
      if (m.from > 0 && old?.items?.length === m.from) m = { ...m, items: old.items.concat(m.items) };
      data.set(m.url, m);
      Own.seen(m);
      if (list?.url === m.url && !Drag.on) render();
    },
    renamed(x) { if (list?.url === x.url) { list = x; render(); } },
    track() { if (list) { view.each((li, i) => li.classList.toggle('now', !!S.track && same(data.get(list.url)?.items?.[i], S.track))); view.sync(); } },
  };
})();

// ---------- own playlists: squares under the queue ----------
const Own = (() => {
  let all = [];
  const dialog = $('#dialog'), form = $('form', dialog), name = $('#plname'), covers = $('#plcovers'), file = $('#plfile');
  let editing = null, cover; // cover: undefined = leave, null = the first track's, text = address or picture
  function render() {
    const add = el('button', 'tile new');
    const sq = el('span', 'sq');
    sq.append(icon('i-plus'));
    add.append(sq, el('span', 'n', W.newPlaylist));
    label(add, W.newPlaylist);
    add.onclick = () => edit(null);
    $('#tiles').replaceChildren(...all.map((p) => {
      const b = el('button', 'tile'), s = el('span', 'sq');
      s.append(Pattern.on(picture({ title: p.title, artist: '', art: p.art }), p));
      b.dataset.id = p.id;
      b.append(s, el('span', 'n', p.title));
      label(b, `${p.title} · ${p.count}`);
      b.onclick = () => Library.open(p);
      return b;
    }), add);
  }
  function edit(p) { // p: a playlist, or null for a new one made of the own queue
    editing = p;
    cover = undefined;
    $('h3', dialog).textContent = p ? W.edit : W.newPlaylist;
    name.value = p ? p.title : '';
    $('#pldelete').hidden = !p;
    $('#plfile2').textContent = p ? W.exportList : W.importList;
    $('#plfile2').hidden = !host;
    $('#plfrom').hidden = !!p || !S.tabs.mine.items.length;
    $('#plfrom input').checked = true;
    choices();
    dialog.hidden = false;
    name.focus();
    name.select();
  }
  function choices() {
    const from = editing ? Library.own()?.url === editing.url ? Library.rows && shownItems() : [] : S.tabs.mine.items;
    const arts = [...new Set(from.map((t) => t.art).filter((a) => a && /^(https:|data:image\/svg)/.test(a) && !a.startsWith('https://cueflow.')))].slice(0, 7);
    const now = cover !== undefined ? cover : editing?.chosen ? editing.art : null;
    const make = (art, value, text) => {
      const b = el('button', 'sq');
      b.type = 'button';
      b.append(picture({ title: name.value || '♪', artist: '', art }));
      b.setAttribute('aria-pressed', now === value);
      label(b, text);
      b.onclick = () => { cover = value; choices(); };
      return b;
    };
    const list = [make(arts[0] || null, null, W.coverFirst), ...arts.map((a) => make(a, a, W.cover))];
    if (now && !arts.includes(now)) list.push(make(now, now, W.coverOwn));
    const up = iconButton('i-image', W.upload, () => file.click(), 'sq up');
    up.type = 'button';
    covers.replaceChildren(...list, up);
  }
  let opened = [];
  const shownItems = () => opened;
  file.onchange = async () => {
    const f = file.files[0];
    file.value = '';
    if (!f) return;
    try {
      const img = await createImageBitmap(f), n = 600, c = el('canvas'), k = Math.min(img.width, img.height);
      c.width = c.height = n;
      c.getContext('2d').drawImage(img, (img.width - k) / 2, (img.height - k) / 2, k, k, 0, 0, n, n);
      cover = c.toDataURL('image/jpeg', 0.88);
      choices();
    } catch { toast(W.badPicture); }
  };
  const close = () => { dialog.hidden = true; };
  form.onsubmit = (e) => {
    e.preventDefault();
    const title = name.value.trim() || W.newPlaylist, extra = cover === undefined ? {} : { cover };
    if (host) post(editing ? { cmd: 'plEdit', id: editing.id, name: title, ...extra } : { cmd: 'plCreate', name: title, on: !$('#plfrom').hidden && $('#plfrom input').checked, ...extra });
    else {
      const p = editing || { id: 'p' + (all.length + 1), kind: 'own', url: 'own:p' + (all.length + 1), items: !$('#plfrom').hidden && $('#plfrom input').checked ? S.tabs.mine.items.map((t) => ({ ...t })) : [] };
      Object.assign(p, { title, count: p.items.length, art: cover || (cover === null ? null : p.art) || p.items[0]?.art, chosen: !!cover || (p.chosen && cover === undefined) });
      if (!editing) all.push(p);
      set(all);
    }
    close();
  };
  $('#pldelete').onclick = () => { // at once: the notice offers "Undo"
    if (host) post({ cmd: 'plDelete', id: editing.id });
    else {
      const gone = editing, at = all.indexOf(gone);
      set(all.filter((p) => p !== gone));
      toast(`${W.deleted} ${gone.title}`, () => { const back = [...all]; back.splice(at, 0, gone); set(back); });
    }
    close();
    Library.back();
  };
  $('#plcancel').onclick = close;
  // To a file and back: the whole list (any service), or a plain "Artist - Title" list from anywhere else.
  $('#plfile2').onclick = () => { post(editing ? { cmd: 'plExport', id: editing.id } : { cmd: 'plImport' }); close(); };
  function set(items) {
    all = items;
    render();
    const now = Library.own();
    const fresh = now && all.find((p) => p.url === now.url);
    if (fresh) Library.renamed(fresh);
  }
  const local = (p, f) => { f(p.items); p.count = p.items.length; p.art = p.chosen ? p.art : p.items[0]?.art; Library.items({ url: p.url, items: p.items }); set(all); };
  $('#qsave').onclick = () => edit(null);
  return {
    set, edit, close, words: render,
    get open() { return !dialog.hidden; },
    seen(m) { if (m.url?.startsWith('own:')) opened = m.items; },
    add(id, item, ref, at = -1) {
      if (host) { post({ cmd: 'plAdd', id, at, ...ref }); return; }
      local(all.find((p) => p.id === id), (x) => x.splice(at < 0 ? x.length : at, 0, { ...item, key: `${item.key}+${++copies}` }));
    },
    move(p, from, to) {
      if (from === to) return;
      if (host) post({ cmd: 'plMove', id: p.id, from, to }); else local(p, (x) => x.splice(to, 0, x.splice(from, 1)[0]));
    },
    remove(p, i) { if (host) post({ cmd: 'plRemove', id: p.id, index: i }); else local(p, (x) => x.splice(i, 1)); },
  };
})();

// ---------- an artist's card ----------
const Artist = (() => {
  const box = $('#artist');
  let now = null;
  function open(name, ref = { from: 'now' }) {
    begin(name);
    if (host) post({ cmd: 'artist', name, ...ref }); else demo(name);
  }
  function show(name, source, url) {
    begin(name);
    if (host) post({ cmd: 'artist', name, source, url }); else demo(name);
  }
  const demo = (name) => set({ name, source: 'spotify', url: 'demo:a', image: Demo.items[2].art, banner: null, listeners: '25 049 слухачів за місяць', followed: false, popular: Demo.items, albums: Demo.lists.filter((l) => l.kind === 'playlist') });
  function begin(name) { closeSearch(false); set({ name, loading: true }); $('#artclose').focus({ preventScroll: true }); }
  function set(m) {
    now = m;
    if (m.failed) { close(); return; }
    box.hidden = false;
    $('#stage').classList.add('covered');
    box.setAttribute('aria-label', m.name);
    const pic = m.banner || m.image;
    const hero = $('.hero', box);
    hero.style.backgroundImage = pic ? `linear-gradient(rgba(10, 10, 14, .05), rgba(10, 10, 14, .9)), url("${pic}")` : '';
    hero.classList.toggle('face', !m.banner && !!m.image);
    $('h2', box).textContent = m.name;
    $('.listeners', box).textContent = m.loading ? W.loading : m.listeners || '';
    const svc = $('.svc', box);
    svc.replaceChildren(...(m.source ? [badge(m.source)] : []));
    const bar = $('.bar', box);
    bar.replaceChildren();
    if (m.popular?.length) {
      const items = m.popular;
      bar.append(pill(W.play, 'i-play', () => play(items[0])));
    }
    if (m.followed != null) {
      const f = pill(m.followed ? W.following : W.follow, null, () => { if (host) post({ cmd: 'follow', on: !m.followed }); set({ ...m, followed: !m.followed }); });
      f.setAttribute('aria-pressed', m.followed);
      bar.append(f);
    }
    if (m.url) bar.append(pill(W.allTracks, null, () => { close(); Library.open({ kind: 'artist', url: m.url, title: m.name }); }));
    document.dispatchEvent(new CustomEvent('artist-render', { detail: { bar, m } })); // artist.js adds its way in
    $('.popular', box).replaceChildren(...(m.popular?.length ? [el('li', 'head', W.popular)] : []), ...(m.popular || []).map((t) =>
      trackRow(t, () => play(t), { from: 'artist', key: t.key }, [plus(t, (where) => addTrack(t, { cmd: 'artistAdd', key: t.key }, where))])));
    $('.albums', box).replaceChildren(...(m.albums || []).map((a) => {
      const b = el('button', 'album'), s = el('span', 'sq');
      s.append(picture({ title: a.title, artist: m.name, art: a.art }));
      b.append(s, el('span', 'n', a.title));
      b.title = a.title;
      b.onclick = () => { close(); Library.open(a); };
      return b;
    }));
    $('.albumhead', box).hidden = !m.albums?.length;
    $('.albumhead', box).textContent = W.albums;
  }
  function play(t) {
    followNext = true;
    if (host) post({ cmd: 'artistPlay', key: t.key }); else { applyQueue({ id: 'auto', items: now.popular.map((x) => ({ ...x })), current: 0, editable: true, kind: 'queue' }); demoPlay(now.popular.indexOf(t)); }
  }
  function close() {
    if (box.hidden) return;
    box.hidden = true;
    $('#stage').classList.remove('covered');
    if (host) post({ cmd: 'artistClose' });
  }
  $('#artclose').onclick = close;
  return { open, show, set, close, get shown() { return !box.hidden; } };
})();
$('#partist').onclick = (e) => { const w = e.target.closest('.who'); if (w) Artist.open(w.dataset.who); };

// ---------- a service's own site (Cueflow puts it under this bar) ----------
const Site = (() => {
  const box = $('#site');
  let noteTimer;
  function set(m) {
    box.hidden = !m.open;
    if (!m.open) return;
    $('.svc', box).replaceChildren(badge(m.source), el('b', '', m.name));
    const n = $('.note', box);
    clearTimeout(noteTimer);
    n.textContent = m.note || W.siteHint;
    n.classList.toggle('told', !!m.note);
    if (m.note) noteTimer = setTimeout(() => { n.textContent = W.siteHint; n.classList.remove('told'); }, 6000);
  }
  $('#siteclose').onclick = () => { if (host) post({ cmd: 'siteClose' }); else set({ open: false }); };
  $('#siteprev').onclick = () => post({ cmd: 'siteBack' });
  $('#siteadd').onclick = () => post({ cmd: 'siteAdd' });
  return {
    set,
    open(id) { if (host) post({ cmd: 'site', id }); else set({ open: true, source: id, name: S.platforms.find((p) => p.id === id)?.name || id }); },
    get shown() { return !box.hidden; },
  };
})();

// ---------- what was listened to: the history and the statistics ----------
const History = (() => {
  const box = $('#history'), list = $('.list', box), stats = $('.stats', box), input = $('#histq'), period = $('#histperiod');
  let view = 'list', data = null, timer;
  const lang = () => document.documentElement.lang || 'uk';
  function open(as = view) {
    Artist.close();
    closeSearch(false);
    view = as;
    box.hidden = false;
    $('#stage').classList.add('covered');
    $('[data-act=history]').classList.add('on');
    render();
    ask();
    if (view === 'list') input.focus({ preventScroll: true });
  }
  function close() {
    if (box.hidden) return;
    box.hidden = true;
    $('#stage').classList.remove('covered');
    $('[data-act=history]').classList.remove('on');
  }
  function ask() {
    if (host) post({ cmd: 'history', text: input.value.trim(), period: period.value });
    else set(Demo.history(input.value.trim()));
  }
  function set(m) { data = m; if (!box.hidden) render(); }
  function when(ms) {
    const d = new Date(ms), now = new Date(), day = (x) => new Date(x.getFullYear(), x.getMonth(), x.getDate()).getTime();
    const time = d.toLocaleTimeString(lang(), { hour: '2-digit', minute: '2-digit' }), diff = (day(now) - day(d)) / 864e5;
    return diff === 0 ? `${W.today} ${time}` : diff === 1 ? `${W.yesterday} ${time}` : `${d.toLocaleDateString(lang(), { day: 'numeric', month: 'short' })} ${time}`;
  }
  const hours = (min) => (min >= 90 ? W.hoursOf(Math.round(min / 6) / 10) : W.minutesOf(min));
  function top(rows, kind) {
    const ol = el('ol', 'top');
    rows.forEach((x, i) => {
      const li = el('li'), b = el('button', 'pick'), th = el('div', 'thumb'), t = el('div', 't');
      th.append(picture({ title: x.name, artist: x.artist || x.name, art: x.art }));
      t.append(el('b', '', x.name), el('span', '', kind === 'track' ? x.artist : W.playsOf(x.plays)));
      b.append(el('span', 'rank', String(i + 1)), th, t, el('span', 'n', kind === 'track' ? W.playsOf(x.plays) : hours(x.min)));
      b.onclick = () => { if (kind === 'artist') Artist.open(x.name, { from: 'name' }); else { close(); openSearch(`${x.artist} ${x.name}`); } };
      li.append(b);
      ol.append(li);
    });
    return ol;
  }
  function render() {
    for (const b of $$('.tabs button', box)) b.setAttribute('aria-selected', b.dataset.view === view);
    input.hidden = view !== 'list';
    period.hidden = view !== 'stats';
    list.hidden = view !== 'list';
    stats.hidden = view !== 'stats';
    if (!data) { list.replaceChildren(loadingRow()); return; }
    if (view === 'list') {
      list.replaceChildren(...(data.items.length ? data.items.map((it) => trackRow(it, () => { if (host) post({ cmd: 'histPlay', index: it.index }); },
        { from: 'history', index: it.index, key: it.key }, [el('span', 'when', when(it.when)), plus(it, (where) => addTrack(it, { cmd: 'histAdd', index: it.index }, where))]))
        : [el('li', 'empty', input.value.trim() ? W.nothing : W.historyEmpty)]));
      return;
    }
    const s = data.stats;
    if (!s.plays) { stats.replaceChildren(el('p', 'empty', W.historyEmpty)); return; }
    const sum = el('p', 'sum');
    sum.append(el('b', '', hours(s.min)), el('span', '', ` · ${W.playsOf(s.plays)}`));
    const cols = el('div', 'cols'), a = el('section'), t = el('section');
    a.append(el('h3', '', W.topArtists), top(s.artists, 'artist'));
    t.append(el('h3', '', W.topTracks), top(s.tracks, 'track'));
    cols.append(a, t);
    stats.replaceChildren(sum, cols);
  }
  for (const b of $$('.tabs button', box)) b.onclick = () => { view = b.dataset.view; render(); ask(); };
  input.addEventListener('input', () => { clearTimeout(timer); timer = setTimeout(ask, 300); });
  period.onchange = () => { store('period', period.value); ask(); };
  $('#histclose').onclick = close;
  return {
    open, close, set, toggle() { if (box.hidden) open(); else close(); },
    get shown() { return !box.hidden; },
    words() {
      box.setAttribute('aria-label', W.heard);
      const [l, s] = $$('.tabs button', box);
      l.textContent = W.heard;
      s.textContent = W.stats;
      input.placeholder = W.historySearch;
      label(input, W.historySearch);
      label($('#histclose'), W.back);
      const was = stored('period', 'month');
      period.replaceChildren(...Object.entries(W.periods).map(([k, v]) => { const o = el('option', '', v); o.value = k; return o; }));
      period.value = was;
      if (!box.hidden) render();
    },
  };
})();
