// Cueflow Connector: page-world script (runs before the site's own code).
// - remembers the site's Media Session action handlers so Cueflow can call play/pause/next/seek directly;
// - tracks whichever <audio>/<video> element actually plays (even detached ones, e.g. Spotify Web);
// - reports now-playing state, likes, playlists and queue (best effort, per-site selectors);
// - captures Amazon Music's synced lyrics responses for the Cueflow lyrics engine;
// - suppresses the "Leave site?" prompt on these music sites so background tab control never blocks.
(() => {
  'use strict';
  if (window.__cueflowInstalled) return;
  window.__cueflowInstalled = true;

  const $ = (sel, root = document) => { try { return root.querySelector(sel); } catch { return null; } };
  const $$ = (sel, root = document) => { try { return [...root.querySelectorAll(sel)]; } catch { return []; } };
  const text = (el) => (el?.textContent || '').trim();
  const click = (sel) => { const el = typeof sel === 'string' ? $(sel) : sel; if (el) { el.click(); return true; } return false; };
  const pressed = (el) => !!el && (el.getAttribute('aria-pressed') === 'true' || el.getAttribute('aria-checked') === 'true');

  // ---------- per-site knowledge (selectors are best effort; Media Session covers the basics) ----------
  const SITES = [
    {
      id: 'ytmusic', name: 'YouTube Music', host: /(^|\.)music\.youtube\.com$/,
      next: '.next-button', prev: '.previous-button',
      like: () => $('ytmusic-player-bar ytmusic-like-button-renderer #button-shape-like button') || $('ytmusic-player-bar .like'),
      liked: function () { return pressed(this.like()); },
      playlists: () => $$('ytmusic-guide-entry-renderer a[href*="playlist?list="]').map(a => ({ title: text(a), url: a.href })),
      queue: () => $$('ytmusic-player-queue-item').map(q => ({ title: text($('.song-title', q)), artist: text($('.byline', q)), current: q.hasAttribute('selected') })),
      search: (q) => `https://music.youtube.com/search?q=${encodeURIComponent(q)}`,
    },
    {
      id: 'soundcloud', name: 'SoundCloud', host: /(^|\.)soundcloud\.com$/,
      next: '.skipControl__next', prev: '.skipControl__previous',
      like: () => $('.playControls .playbackSoundBadge__like'),
      liked: function () { return !!this.like()?.classList.contains('sc-button-selected'); },
      title: () => $('.playbackSoundBadge__titleLink')?.getAttribute('title'),
      artist: () => text($('.playbackSoundBadge__lightLink')),
      playlists: () => $$('a.playableTile__mainHeading[href*="/sets/"], .soundTitle__title[href*="/sets/"]').slice(0, 50).map(a => ({ title: text(a), url: a.href })),
      queue: () => $$('.queue__itemWrapper').map(q => ({ title: text($('.queueItemView__title', q)), artist: text($('.queueItemView__username', q)), current: q.classList.contains('queue__itemWrapper--active') })),
      search: (q) => `https://soundcloud.com/search/sounds?q=${encodeURIComponent(q)}`,
    },
    {
      id: 'amazon', name: 'Amazon Music', host: /(^|\.)music\.amazon\./,
      next: 'music-button[icon-name="next"]', prev: 'music-button[icon-name="previous"]',
      like: () => $('music-horizontal-item music-button[icon-name="like"], music-button[icon-name="like"], music-button[icon-name="liked"]'),
      liked: () => !!$('music-button[icon-name="liked"]'),
      playlists: () => $$('a[href*="/my/playlists/"], a[href*="/user-playlists/"]').map(a => ({ title: text(a) || a.getAttribute('aria-label') || '', url: a.href })),
      search: (q) => `${location.origin}/search/${encodeURIComponent(q)}`,
    },
    {
      id: 'applemusic', name: 'Apple Music', host: /(^|\.)music\.apple\.com$/,
      next: 'button[data-testid="next-button"], .playback-controls__next', prev: 'button[data-testid="previous-button"], .playback-controls__prev',
      like: () => $('button[data-testid="favorite-button"]'),
      liked: function () { return pressed(this.like()); },
      playlists: () => $$('a[href*="/library/playlist/"], a[href*="/playlist/"]').slice(0, 80).map(a => ({ title: text(a), url: a.href })),
      search: (q) => `https://music.apple.com/search?term=${encodeURIComponent(q)}`,
    },
    {
      id: 'spotifyweb', name: 'Spotify Web', host: /(^|\.)open\.spotify\.com$/,
      next: '[data-testid="control-button-skip-forward"]', prev: '[data-testid="control-button-skip-back"]',
      like: () => $('[data-testid="now-playing-widget"] button[data-testid="add-button"]') || $('[data-testid="now-playing-widget"] button[aria-checked]'),
      liked: function () { return pressed(this.like()); },
      playlists: () => $$('[data-testid="rootlist-item"] a[href^="/playlist/"], nav a[href^="/playlist/"]').map(a => ({ title: text(a) || a.getAttribute('aria-label') || '', url: a.href })),
      queue: () => $$('[data-testid="queue-page"] [data-testid="tracklist-row"]').map(r => ({ title: text($('a[data-testid="internal-track-link"] div', r)), artist: text($('a[href^="/artist/"]', r)) })),
      search: (q) => `https://open.spotify.com/search/${encodeURIComponent(q)}`,
    },
  ];
  const SITE = SITES.find(s => s.host.test(location.hostname));
  if (!SITE) return;

  // ---------- "Leave site?" suppression ----------
  const addListener = EventTarget.prototype.addEventListener;
  EventTarget.prototype.addEventListener = function (type, fn, opts) {
    if (type === 'beforeunload' && this === window) return undefined;
    return addListener.call(this, type, fn, opts);
  };
  try {
    Object.defineProperty(window, 'onbeforeunload', { configurable: true, get() { return null; }, set() { } });
  } catch { /* already non-configurable */ }

  // ---------- Media Session capture ----------
  const handlers = Object.create(null);
  const ms = navigator.mediaSession;
  if (ms && typeof ms.setActionHandler === 'function') {
    const original = ms.setActionHandler.bind(ms);
    ms.setActionHandler = (action, handler) => {
      handlers[action] = handler;
      try { return original(action, handler); } catch { return undefined; }
    };
  }

  // ---------- media element capture ----------
  let media = null;
  const watch = (el) => {
    if (el.__cueflow) return;
    el.__cueflow = true;
    for (const ev of ['play', 'playing', 'pause', 'ended', 'seeked', 'durationchange', 'loadedmetadata']) {
      el.addEventListener(ev, () => schedule(), { passive: true });
    }
  };
  const nativePlay = HTMLMediaElement.prototype.play;
  HTMLMediaElement.prototype.play = function () {
    media = this;
    watch(this);
    return nativePlay.apply(this, arguments);
  };
  const findMedia = () => {
    const els = $$('audio, video');
    const playing = els.find(e => !e.paused && !e.muted);
    if (playing) { media = playing; watch(playing); }
    return media || els[0] || null;
  };

  // ---------- Amazon Music: capture synced-lyrics API responses ----------
  if (SITE.id === 'amazon') {
    const nativeFetch = window.fetch;
    window.fetch = async function (...args) {
      const res = await nativeFetch.apply(this, args);
      try {
        const url = typeof args[0] === 'string' ? args[0] : args[0]?.url || '';
        if (/lyric/i.test(url)) res.clone().json().then(payload => post({ type: 'lyrics', payload })).catch(() => { });
      } catch { /* ignore */ }
      return res;
    };
  }

  // ---------- state reporting ----------
  const post = (msg) => window.postMessage({ __cueflow: 'to-ext', msg }, location.origin);

  const bestArtwork = (md) => {
    const list = md?.artwork ? [...md.artwork] : [];
    if (!list.length) return '';
    const size = (a) => parseInt((a.sizes || '0x0').split('x')[0], 10) || 0;
    list.sort((a, b) => size(b) - size(a));
    return list[0].src || '';
  };

  const collect = () => {
    const m = findMedia();
    const md = ms?.metadata;
    let liked = null;
    try { liked = SITE.liked ? SITE.liked() : null; } catch { liked = null; }
    const title = md?.title || (SITE.title && SITE.title()) || '';
    return {
      type: 'state',
      site: SITE.id,
      siteName: SITE.name,
      url: location.href,
      title,
      artist: md?.artist || (SITE.artist && SITE.artist()) || '',
      album: md?.album || '',
      artwork: bestArtwork(md),
      position: m ? m.currentTime || 0 : 0,
      duration: m && isFinite(m.duration) ? m.duration : 0,
      playing: m ? !m.paused : ms?.playbackState === 'playing',
      liked,
      canLike: !!(SITE.like && SITE.like()),
      hasMedia: !!(m || title),
    };
  };

  let last = '';
  let lastSent = 0;
  let pending = false;
  const send = () => {
    pending = false;
    const s = collect();
    if (!s.hasMedia) return;
    // Position keeps changing; send it on change of anything else, or every 5 s as a drift correction.
    const key = JSON.stringify({ ...s, position: 0 });
    const now = Date.now();
    if (key !== last || now - lastSent > 5000) {
      last = key;
      lastSent = now;
      post(s);
    }
  };
  const schedule = () => { if (!pending) { pending = true; setTimeout(send, 150); } };
  setInterval(send, 1000);

  // Playlists / queue change rarely: report every 20 s when they change.
  let lastLists = '';
  setInterval(() => {
    let playlists = [], queue = [];
    try { playlists = SITE.playlists ? SITE.playlists().filter(p => p.title && p.url) : []; } catch { }
    try { queue = SITE.queue ? SITE.queue().filter(q => q.title) : []; } catch { }
    const key = JSON.stringify([playlists, queue]);
    if (key !== lastLists) {
      lastLists = key;
      post({ type: 'lists', site: SITE.id, playlists: dedupe(playlists), queue });
    }
  }, 20000);
  const dedupe = (items) => { const seen = new Set(); return items.filter(i => !seen.has(i.url) && seen.add(i.url)); };

  // ---------- commands from Cueflow ----------
  const run = async (cmd) => {
    const m = findMedia();
    switch (cmd.cmd) {
      case 'play':
        if (handlers.play) handlers.play({ action: 'play' }); else if (m) await m.play().catch(() => { });
        break;
      case 'pause':
        if (handlers.pause) handlers.pause({ action: 'pause' }); else m?.pause();
        break;
      case 'toggle': {
        const playing = m ? !m.paused : ms?.playbackState === 'playing';
        await run({ cmd: playing ? 'pause' : 'play' });
        break;
      }
      case 'next':
        if (!click(SITE.next) && handlers.nexttrack) handlers.nexttrack({ action: 'nexttrack' });
        break;
      case 'prev':
        if (!click(SITE.prev) && handlers.previoustrack) handlers.previoustrack({ action: 'previoustrack' });
        break;
      case 'seek': {
        const t = Number(cmd.value) || 0;
        if (handlers.seekto) handlers.seekto({ action: 'seekto', seekTime: t, fastSeek: false });
        else if (m) m.currentTime = t;
        break;
      }
      case 'like':
      case 'unlike': {
        const want = cmd.cmd === 'like';
        if (SITE.liked && SITE.liked() !== want) click(SITE.like());
        break;
      }
      case 'search':
        if (SITE.search && cmd.value) location.assign(SITE.search(String(cmd.value)));
        break;
    }
    schedule();
  };

  window.addEventListener('message', (e) => {
    if (e.source !== window || !e.data || e.data.__cueflow !== 'to-page') return;
    run(e.data.cmd).catch(() => { });
  });
})();
