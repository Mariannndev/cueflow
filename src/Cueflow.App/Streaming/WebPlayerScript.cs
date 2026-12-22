namespace Cueflow.Streaming;

/// <summary>
/// Page-world script injected into every hosted web player before the site's own code. It is the Cueflow Connector's
/// content script (browser-extension/content/main.js) adapted for WebView2: messages go through
/// <c>chrome.webview.postMessage</c> instead of extension ports. It only observes the site's own player and presses
/// its own controls (Media Session handlers, buttons, the playing media element); it never touches the stream.
/// It also reports which key systems (DRM) the runtime offers and when the site's request for one is refused,
/// so Cueflow can say "needs browser" instead of failing silently.
/// </summary>
internal static class WebPlayerScript
{
    public const string Source = """
// No frame of a hosted player may open the microphone: the permission given for a moment to pick the
// output device must not reach it.
(() => {
  const refuse = () => Promise.reject(new DOMException('Not allowed', 'NotAllowedError'));
  try {
    if (navigator.mediaDevices) Object.defineProperty(navigator.mediaDevices, 'getUserMedia', { value: refuse, configurable: false, writable: false });
    for (const k of ['getUserMedia', 'webkitGetUserMedia'])
      if (k in navigator) Object.defineProperty(navigator, k, { value: (_c, _ok, err) => err?.(new DOMException('Not allowed', 'NotAllowedError')), configurable: false, writable: false });
  } catch { }
})();
(() => {
  'use strict';
  if (window.__cueflowWebPlayer || window.top !== window || !window.chrome || !window.chrome.webview) return;
  window.__cueflowWebPlayer = true;

  const $ = (sel, root = document) => { try { return root.querySelector(sel); } catch { return null; } };
  const $$ = (sel, root = document) => { try { return [...root.querySelectorAll(sel)]; } catch { return []; } };
  const text = (el) => (el?.textContent || '').trim();
  const click = (sel) => { const el = typeof sel === 'string' ? $(sel) : sel; if (el) { el.click(); return true; } return false; };
  const pressed = (el) => !!el && (el.getAttribute('aria-pressed') === 'true' || el.getAttribute('aria-checked') === 'true');
  const post = (msg) => { try { window.chrome.webview.postMessage(msg); } catch { } };

  const expRe = /explicit|нецензур|ненорматив|віков|explizit|explicite|explícit|неприст|sansür|露骨|무삭제/i;
  const hasExp = (root) => !!root && (
    !!$('[data-testid*="explicit" i]', root) ||
    $$('[aria-label], [title], [data-testid=tag]', root).some(s => !s.closest('a, button') && (expRe.test((s.getAttribute('aria-label') || '') + ' ' + (s.title || '')) || (s.tagName === 'SPAN' && text(s) === 'E')))
  );

  const SITES = [
    {
      id: 'ytmusic', name: 'YouTube Music', host: /(^|\.)music\.youtube\.com$/,
      play: '#play-pause-button', next: '.next-button', prev: '.previous-button',
      advert: () => !!$('.ad-showing'),
      like: () => $('ytmusic-player-bar ytmusic-like-button-renderer #button-shape-like button') || $('ytmusic-player-bar .like'),
      liked: function () { return pressed(this.like()); },
      explicit: () => {
        const bar = $('ytmusic-player-bar');
        if (bar && $$('ytmusic-inline-badge-renderer', bar).some(b => /EXPLICIT/i.test(b.data?.icon?.iconType || '') || expRe.test((b.getAttribute('aria-label') || '') + ' ' + (b.querySelector('[aria-label]')?.getAttribute('aria-label') || '')))) return true;
        const q = $('ytmusic-player-queue-item[selected]');
        return !!(q && (q.data?.badges || []).some(b => /EXPLICIT/i.test(b?.musicInlineBadgeRenderer?.icon?.iconType || '')));
      },
    },
    {
      id: 'soundcloud', name: 'SoundCloud', host: /(^|\.)soundcloud\.com$/,
      play: '.playControls .playControl', next: '.skipControl__next', prev: '.skipControl__previous',
      like: () => $('.playControls .playbackSoundBadge__like'),
      liked: function () { return !!this.like()?.classList.contains('sc-button-selected'); },
      title: () => $('.playbackSoundBadge__titleLink')?.getAttribute('title'),
      artist: () => text($('.playbackSoundBadge__lightLink')),
    },
    {
      id: 'amazon', name: 'Amazon Music', host: /(^|\.)music\.amazon\./,
      play: 'music-button[icon-name="play"]', next: 'music-button[icon-name="next"]', prev: 'music-button[icon-name="previous"]',
      like: () => $('music-button[icon-name="like"], music-button[icon-name="liked"]'),
      liked: () => !!$('music-button[icon-name="liked"]'),
      explicit: () => hasExp($('#transport, music-horizontal-item')) || /\[Explicit\]/i.test(navigator.mediaSession?.metadata?.title || ''),
    },
    {
      id: 'applemusic', name: 'Apple Music', host: /(^|\.)music\.apple\.com$/,
      play: 'button[data-testid="play-pause-button"], .playback-play__play',
      next: 'button[data-testid="next-button"], .playback-controls__next', prev: 'button[data-testid="previous-button"], .playback-controls__prev',
      like: () => $('button[data-testid="favorite-button"]'),
      liked: function () { return pressed(this.like()); },
      explicit: () => hasExp($('amp-chrome-player, .web-chrome-playback-lcd, [class*="lcd"]')),
    },
    {
      id: 'deezer', name: 'Deezer', host: /(^|\.)deezer\.com$/,
      play: '[data-testid="play_button_play"], [data-testid="play_button_pause"]',
      next: '[data-testid="next_track_button"]', prev: '[data-testid="previous_track_button"]',
      like: () => $('[data-testid="add_to_favorite_button"], [data-testid="remove_from_favorite_button"]'),
      liked: () => !!$('[data-testid="remove_from_favorite_button"]'),
      explicit: () => hasExp($('#page_player, [data-testid="player"]')),
    },
    {
      id: 'spotifyweb', name: 'Spotify', host: /(^|\.)open\.spotify\.com$/,
      play: '[data-testid="control-button-playpause"]',
      next: '[data-testid="control-button-skip-forward"]', prev: '[data-testid="control-button-skip-back"]',
      like: () => $('[data-testid="now-playing-widget"] button[aria-checked]') || $('[data-testid="now-playing-bar"] button[aria-checked]:not([data-testid^="control-button"])'),
      // On a saved track the button opens a playlist menu instead; the site's own shortcut (Alt+Shift+B) removes it.
      unlike: () => document.body.dispatchEvent(new KeyboardEvent('keydown', { key: 'B', code: 'KeyB', keyCode: 66, altKey: true, shiftKey: true, bubbles: true, cancelable: true })),
      liked: function () { return pressed(this.like()); },
      explicit: () => hasExp($('[data-testid="now-playing-widget"]') || $('[data-testid="now-playing-bar"]')),
    },
  ];
  const SITE = SITES.find(s => s.host.test(location.hostname));

  // ---------- DRM: report what the runtime offers and what the site asked for ----------
  const eme = navigator.requestMediaKeySystemAccess?.bind(navigator);
  if (eme) {
    navigator.requestMediaKeySystemAccess = function (keySystem, configs) {
      return eme(keySystem, configs).then(
        (access) => { post({ type: 'drm', event: 'granted', keySystem }); return access; },
        (err) => { post({ type: 'drm', event: 'refused', keySystem, message: String(err && (err.message || err.name) || err) }); throw err; });
    };
  }
  // A licence / CDM failure is the real "protected content cannot play here" signal (probing refusals are normal).
  if (window.MediaKeySession) {
    for (const name of ['generateRequest', 'update']) {
      const native = MediaKeySession.prototype[name];
      if (typeof native !== 'function') continue;
      MediaKeySession.prototype[name] = function (...args) {
        return native.apply(this, args).catch((err) => {
          post({ type: 'drm', event: 'session-failed', step: name, message: String(err && (err.message || err.name) || err) });
          throw err;
        });
      };
    }
  }
  const probe = async () => {
    const cfg = [{ initDataTypes: ['cenc'], audioCapabilities: [{ contentType: 'audio/mp4; codecs="mp4a.40.2"' }] }];
    const result = {};
    for (const ks of ['com.widevine.alpha', 'com.microsoft.playready.recommendation', 'com.microsoft.playready', 'org.w3.clearkey']) {
      try { await eme(ks, cfg); result[ks] = true; } catch { result[ks] = false; }
    }
    post({ type: 'keysystems', result });
  };
  if (eme) setTimeout(probe, 500); else post({ type: 'keysystems', result: {} });

  if (!SITE) { post({ type: 'page', site: '', url: location.href }); return; }

  // ---------- "Leave site?" suppression (Cueflow navigates the hidden page itself) ----------
  const addListener = EventTarget.prototype.addEventListener;
  EventTarget.prototype.addEventListener = function (type, fn, opts) {
    if (type === 'beforeunload' && this === window) return undefined;
    return addListener.call(this, type, fn, opts);
  };
  try { Object.defineProperty(window, 'onbeforeunload', { configurable: true, get() { return null; }, set() { } }); } catch { }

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
  let volume = null, glides = 0;
  const watch = (el) => {
    if (el.__cueflow) return;
    el.__cueflow = true;
    for (const ev of ['play', 'playing', 'pause', 'ended', 'seeked', 'durationchange', 'loadedmetadata']) {
      // "playing" is told at once: a track switch waits for exactly that.
      el.addEventListener(ev, ev === 'playing' ? () => { last = ''; send(); } : () => schedule(), { passive: true });
    }
    el.addEventListener('encrypted', () => {
      el.__protected = true;
      if (el.__node) post({ type: 'fx', event: 'protected' }); // the page can no longer read it: start it afresh
      post({ type: 'drm', event: 'encrypted' });
    }, { passive: true });
    el.addEventListener('ratechange', () => rate(el), { passive: true });
    for (const ev of ['loadedmetadata', 'playing']) el.addEventListener(ev, () => { rate(el); hook(el); wantSink(); }, { passive: true });
    el.addEventListener('error', () => {
      const e = el.error;
      post({ type: 'mediaError', code: e ? e.code : 0, message: e ? e.message || '' : '' });
    }, { passive: true });
    if (volume !== null) { try { el.volume = volume; } catch { } }
  };
  // Looping or silent clips next to the cover (Spotify's Canvas) are not the track.
  const isMusic = (el) => !el.muted && !el.defaultMuted && !el.loop;
  const played = new Set();
  const nativePlay = HTMLMediaElement.prototype.play;
  HTMLMediaElement.prototype.play = function () {
    played.add(this); // judged later: a page may start its player muted for a moment
    watch(this);
    return nativePlay.apply(this, arguments);
  };
  const findMedia = () => {
    if (media && !isMusic(media)) media = null;
    for (const e of played) if (e.paused && e !== media && !e.isConnected && played.size > 8) played.delete(e);
    const els = [...new Set([...played, ...$$('audio, video')])].filter(isMusic);
    const playing = media && !media.paused ? media : els.find(e => !e.paused);
    if (playing) { media = playing; watch(playing); }
    return media || els[0] || null;
  };
  // Diagnostics (the stage script's "web" verb): every element the page played and which one counts as the track.
  window.__cueflowMedia = () => [...new Set([...played, ...$$('audio, video')])].map(e => [e === media ? '*' : '', e.tagName, (e.currentSrc || '').slice(0, 50), 'loop=' + e.loop, 'muted=' + e.muted, 'paused=' + e.paused, e.currentTime.toFixed(1) + '/' + (e.duration || 0).toFixed(1), 'in=' + e.isConnected].join(' '));

  // ---------- sound effects ----------
  // Speed works on any player. EQ, reverb, echo and 8D need to read the sound, which a page may only do when it is
  // not protected (DRM) and not from another origin: otherwise the element is left exactly as it is.
  let fx = null, ac = null, graph = null;
  const BANDS = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
  const needsGraph = () => !!fx && (fx.eq.some(g => Math.abs(g) > 0.05) || fx.reverb > 0 || fx.echo > 0 || fx.eightD
    || fx.muffle > 0 || fx.thin > 0 || fx.warmth > 0 || fx.width !== 1 || fx.karaoke);
  const rate = (el) => {
    const s = fx ? fx.speed : 1;
    if (s === 1 && !el.__rated) return;
    try {
      el.preservesPitch = s === 1 || !!fx?.keepPitch;
      el.defaultPlaybackRate = s;
      if (Math.abs(el.playbackRate - s) > 0.001) el.playbackRate = s;
      el.__rated = s !== 1;
    } catch { }
  };
  const readable = (el) => {
    if (el.mediaKeys || el.__protected || !el.currentSrc) return false;
    try { const u = new URL(el.currentSrc, location.href); return u.protocol === 'blob:' || u.origin === location.origin || el.crossOrigin !== null; }
    catch { return false; }
  };
  const impulse = (room) => {
    const len = Math.floor(ac.sampleRate * (0.6 + room * 2.4)), b = ac.createBuffer(2, len, ac.sampleRate);
    for (let c = 0; c < 2; c++) { const d = b.getChannelData(c); for (let i = 0; i < len; i++) d[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / len, 3) * 0.35; }
    return b;
  };
  const build = () => {
    const g = () => ac.createGain();
    const input = g(), sum = g(), dry = g(), wet = g(), mix = g(), fb = g(), echoWet = g(), depth = g();
    const eq = BANDS.map((f, i) => { const b = ac.createBiquadFilter(); b.type = i === 0 ? 'lowshelf' : i === 9 ? 'highshelf' : 'peaking'; b.frequency.value = f; b.Q.value = 1.4; return b; });
    const delay = ac.createDelay(2), verb = ac.createConvolver(), pan = ac.createStereoPanner(), lfo = ac.createOscillator(), limit = ac.createDynamicsCompressor();
    limit.threshold.value = -3; limit.knee.value = 0; limit.ratio.value = 20; limit.attack.value = 0.003; limit.release.value = 0.2;
    // Mid and side: the side scaled for width, the middle (where the voice sits) dropped for karaoke, its bass kept.
    input.channelCount = 2; input.channelCountMode = 'explicit';
    const split = ac.createChannelSplitter(2), join = ac.createChannelMerger(2);
    const half = (v) => { const n = g(); n.gain.value = v; return n; };
    const midL = half(0.5), midR = half(0.5), sideL = half(0.5), sideR = half(-0.5), mid = g(), side = g(), midGain = g(), bass = ac.createBiquadFilter(), bassGain = g(), width = g(), minus = half(-1);
    bass.type = 'lowpass'; bass.frequency.value = 160;
    input.connect(split);
    split.connect(midL, 0); split.connect(midR, 1); split.connect(sideL, 0); split.connect(sideR, 1);
    midL.connect(mid); midR.connect(mid); sideL.connect(side); sideR.connect(side);
    mid.connect(midGain); mid.connect(bass); bass.connect(bassGain);
    for (const n of [midGain, bassGain]) { n.connect(join, 0, 0); n.connect(join, 0, 1); }
    side.connect(width); width.connect(join, 0, 0); width.connect(minus); minus.connect(join, 0, 1);
    const low = ac.createBiquadFilter(), high = ac.createBiquadFilter(), drive = ac.createWaveShaper();
    low.type = 'lowpass'; high.type = 'highpass'; drive.oversample = '2x';
    join.connect(high); high.connect(low); low.connect(drive);
    let tail = drive;
    for (const b of eq) { tail.connect(b); tail = b; }
    tail.connect(sum); tail.connect(delay); delay.connect(fb); fb.connect(delay); delay.connect(echoWet); echoWet.connect(sum);
    sum.connect(dry); dry.connect(mix); sum.connect(verb); verb.connect(wet); wet.connect(mix);
    mix.connect(pan); pan.connect(limit); limit.connect(ac.destination);
    lfo.connect(depth); depth.connect(pan.pan); lfo.start();
    return { input, eq, delay, fb, echoWet, verb, wet, dry, lfo, depth, low, high, drive, midGain, bassGain, width, room: -1, warmth: -1 };
  };
  const tune = () => {
    graph.eq.forEach((b, i) => { b.gain.value = fx.eq[i] || 0; });
    graph.input.gain.value = Math.pow(10, -Math.max(0, ...fx.eq) * 0.5 / 20); // headroom for the boost
    graph.delay.delayTime.value = fx.echoMs / 1000;
    graph.low.frequency.value = fx.muffle > 0 ? 18000 * Math.pow(0.02, fx.muffle) : 22000;
    graph.high.frequency.value = fx.thin > 0 ? 20 * Math.pow(70, fx.thin) : 10;
    graph.width.gain.value = fx.karaoke ? Math.max(1, fx.width) * 1.4 : fx.width;
    graph.midGain.gain.value = fx.karaoke ? 0 : 1;
    graph.bassGain.gain.value = fx.karaoke ? 1 : 0;
    if (graph.warmth !== fx.warmth) {
      const k = fx.warmth * 4;
      graph.drive.curve = k > 0 ? Float32Array.from({ length: 1024 }, (_, i) => Math.tanh(k * (i / 511.5 - 1)) / Math.tanh(k)) : null;
      graph.warmth = fx.warmth;
    }
    graph.fb.gain.value = fx.echo * 0.6;
    graph.echoWet.gain.value = fx.echo;
    if (fx.reverb > 0 && graph.room !== fx.room) { graph.verb.buffer = impulse(fx.room); graph.room = fx.room; }
    graph.wet.gain.value = fx.reverb;
    graph.dry.gain.value = 1 - fx.reverb * 0.35;
    graph.lfo.frequency.value = fx.eightDRate;
    graph.depth.gain.value = fx.eightD ? 0.85 : 0;
  };
  const route = (el) => {
    const to = needsGraph() ? graph.input : ac.destination;
    if (el.__to === to) return;
    el.__node.disconnect();
    el.__node.connect(to);
    el.__to = to;
  };
  const hook = (el) => {
    if (!needsGraph() || el.__node || el.paused || el.readyState < 3 || !isMusic(el) || !readable(el)) return;
    if (!ac) { ac = new AudioContext({ latencyHint: 'playback' }); ac.onstatechange = () => applyFx(); }
    if (ac.state !== 'running') { ac.resume(); return; } // never take the sound into a sleeping context
    graph ||= build();
    tune();
    el.__node = ac.createMediaElementSource(el);
    route(el);
  };
  const applyFx = () => {
    if (!fx) return;
    if (graph) tune();
    for (const el of new Set([...played, ...$$('audio, video')])) {
      if (!isMusic(el)) continue;
      watch(el);
      rate(el);
      if (el.__node) route(el); else hook(el);
    }
  };

  // ---------- output device ----------
  // The host picks the device by its Windows name; the page knows it only while it may see the devices.
  let sinkLabel = '', sinkId = '', sinkAsked = 0;
  const sinkTargets = () => [...new Set([...played, ...$$('audio, video')])].filter(e => typeof e.setSinkId === 'function');
  const sinkOk = () => sinkTargets().every(e => (e.sinkId || '') === sinkId) && (!ac || typeof ac.setSinkId !== 'function' || (typeof ac.sinkId === 'string' ? ac.sinkId : '') === sinkId);
  const wantSink = () => {
    if (!sinkLabel || sinkOk() || Date.now() - sinkAsked < 3000) return;
    sinkAsked = Date.now();
    post({ type: 'sink', need: true });
  };
  const setSink = async (label, id) => {
    sinkLabel = label || '';
    let ok = true;
    try {
      if (sinkLabel) {
        const outs = (await navigator.mediaDevices.enumerateDevices()).filter(d => d.kind === 'audiooutput' && d.deviceId && d.deviceId !== 'default' && d.deviceId !== 'communications');
        const hit = outs.find(d => d.label === sinkLabel) || outs.find(d => d.label.toLowerCase() === sinkLabel.toLowerCase());
        sinkId = hit ? hit.deviceId : '';
        ok = !!hit;
      } else sinkId = '';
      await Promise.all(sinkTargets().filter(e => (e.sinkId || '') !== sinkId).map(e => e.setSinkId(sinkId).catch(() => { ok = false; })));
      if (ac && typeof ac.setSinkId === 'function') await ac.setSinkId(sinkId).catch(() => { ok = false; });
    } catch { ok = false; }
    post({ type: 'sinkDone', id, ok });
  };
  try { navigator.mediaDevices?.addEventListener('devicechange', () => { sinkAsked = 0; wantSink(); }); } catch { }

  // ---------- Amazon Music: synced lyrics responses ----------
  if (SITE.id === 'amazon') {
    const nativeFetch = window.fetch;
    window.fetch = async function (...args) {
      const res = await nativeFetch.apply(this, args);
      try {
        const url = typeof args[0] === 'string' ? args[0] : args[0]?.url || '';
        if (/lyric/i.test(url)) res.clone().json().then(payload => post({ type: 'lyrics', payload })).catch(() => { });
      } catch { }
      return res;
    };
  }

  // ---------- state ----------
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
    let liked = null, explicit = false;
    try { liked = SITE.liked ? SITE.liked() : null; } catch { liked = null; }
    try { explicit = !!(SITE.explicit && SITE.explicit()); } catch { explicit = false; }
    const title = md?.title || (SITE.title && SITE.title()) || '';
    let advert = false;
    try { advert = !!(SITE.advert && SITE.advert()); } catch { }
    return {
      type: 'state',
      site: SITE.id,
      url: location.href,
      title,
      artist: md?.artist || (SITE.artist && SITE.artist()) || '',
      album: md?.album || '',
      artwork: bestArtwork(md),
      position: m ? m.currentTime || 0 : 0,
      duration: m && isFinite(m.duration) ? m.duration : 0,
      playing: m ? !m.paused : ms?.playbackState === 'playing',
      volume: m ? m.volume : -1,
      rate: m ? m.playbackRate : 1,
      fxLimited: m && m.currentSrc && m.readyState >= 2 ? !m.__node && !readable(m) : null, // null: nothing loaded, not known
      liked,
      explicit,
      hasMedia: !!(m || title),
      advert,
      // Spotify's Canvas: the short looping video the artist set for this track (shown in the "Now playing" panel).
      canvas: SITE.id === 'spotifyweb' ? (document.querySelector('video[src*="canvaz.scdn.co"], video[src*="canvas"]')?.src || '') : '',
    };
  };

  let lastPress = { at: 0, url: '' };
  let last = '';
  let lastSent = 0;
  let pending = false;
  const send = () => {
    pending = false;
    const s = collect();
    if (!s.hasMedia) return;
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
  addListener.call(document, 'DOMContentLoaded', () => post({ type: 'page', site: SITE.id, url: location.href }));

  // ---------- commands from Cueflow ----------
  const plain = (t) => String(t || '').toLowerCase().replace(/\s+/g, ' ').trim();
  // The track the open page is about, as its header names it ('' when that can't be told).
  const header = () => {
    let shown = text($('[data-testid="track-page"] [data-testid="entityTitle"], #content .fullHero .soundTitle__title'));
    if (!shown) { try { shown = text($('iframe.webiIframe')?.contentDocument?.querySelector('h1')); } catch { } }
    return plain(shown);
  };
  // Spotify plays an account on one device at a time. When its bar names another one ("Playing on DESK": the Spotify
  // app, a phone), this page's buttons only steer that device.
  const playerBar = () => SITE.id === 'spotifyweb' ? $('[data-testid=now-playing-bar]') : null;
  const elsewhere = () => {
    const bar = playerBar();
    return !!bar && $$('button', bar).some(b => /відтворюється на|playing on|воспроизводится на|lecture sur|wiedergabe auf|reproduciendo en/i.test(b.innerText || ''));
  };
  // openFrom: where the page was when Cueflow last moved it to another page in place (null: loaded where it is).
  // headFrom: the track it named then. As long as it still does, its play button is that track's as well.
  let starts = 0, opened = Date.now(), openFrom = null, headFrom = '';
  const run = async (cmd) => {
    if (cmd.cmd === 'open') { opened = Date.now(); openFrom = location.pathname + location.search; headFrom = header(); }
    // The first state of the new track is told even when it looks like the last one sent.
    if (cmd.cmd === 'open' || cmd.cmd === 'start') { last = ''; lastSent = 0; }
    const m = findMedia();
    switch (cmd.cmd) {
      case 'play':
        if (handlers.play && m) handlers.play({ action: 'play' });
        else if (m && m.src) await m.play().catch(() => click(SITE.play));
        else click(SITE.play);
        break;
      case 'pause':
        starts++; // a start that is still looking for its button must not press it after this
        if (!(m && !m.paused) && elsewhere()) break; // the other device's music is not what is to be stopped
        // The site's own button turns between play and pause: where nothing plays it would start something.
        if (handlers.pause) handlers.pause({ action: 'pause' }); else if (m) m.pause(); else if (ms?.playbackState === 'playing') click(SITE.play);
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
      case 'fx':
        fx = cmd.value;
        applyFx();
        wantSink();
        break;
      case 'sink':
        setSink(cmd.value?.label, cmd.value?.id);
        break;
      case 'volume': {
        // Glide to the new volume over ~150 ms: the steps of Cueflow's fades are not heard as jumps.
        const to = Math.max(0, Math.min(1, Number(cmd.value))), els = $$('audio, video').concat(media ? [media] : []);
        const from = volume === null ? to : volume, turn = ++glides, t0 = performance.now();
        volume = to;
        const step = () => {
          if (turn !== glides) return;
          const k = Math.min(1, (performance.now() - t0) / 150), v = from + (to - from) * k;
          for (const el of els) { try { el.volume = v; } catch { } }
          if (k < 1) setTimeout(step, 16); // a timer, not a frame: the player page is never drawn
        };
        if (Math.abs(to - from) < 0.002) { for (const el of els) { try { el.volume = to; } catch { } } }
        else step();
        break;
      }
      case 'open':
        // Go to another page of the site without reloading it (both sites route on popstate).
        if (SITE.id === 'ytmusic') {
          const u = new URL(cmd.value, location.origin), videoId = u.searchParams.get('v');
          if (videoId) $('ytmusic-app')?.dispatchEvent(new CustomEvent('yt-navigate', { bubbles: true, composed: true, detail: { endpoint: { watchEndpoint: { videoId } } } }));
          else location.href = cmd.value;
          break;
        }
        history.pushState({}, '', cmd.value);
        dispatchEvent(new PopStateEvent('popstate', { state: {} }));
        break;
      case 'start': {
        // Press the play button of the track page Cueflow opened, as soon as the page shows that track.
        const { url, title, head, button } = cmd.value, turn = ++starts, from = Date.now();
        // Does the page already show this track? Only then may its button be pressed at once; when that can't be
        // told, the old wait (0.7 s after the page was moved) stays.
        const showsTrack = () => {
          const want = new URL(url, location.origin), v = want.searchParams.get('v');
          if (v && new URLSearchParams(location.search).get('v') !== v) return false;
          if (openFrom === null) return true; // loaded at this address and not moved since: all of it is this track's
          if (v) return openFrom !== location.pathname + location.search; // YouTube Music changes its address itself once there
          // SoundCloud's address is changed by Cueflow at once; its header names the track once it is drawn.
          return !!plain(title) && header() === plain(title);
        };
        const stillBefore = () => openFrom !== null && headFrom !== '' && headFrom !== plain(title) && header() === headFrom;
        const find = () => {
          for (const sel of button.split('|')) {
            const [frame, inner] = sel.split('>>').map(x => x.trim()); // "iframe >> button": the site's own frame
            let el = null;
            try { el = inner ? $(frame)?.contentDocument?.querySelector(inner) : $(frame); } catch { }
            if (el) return el;
          }
          return null;
        };
        while (turn === starts && Date.now() - from < 2300) {
          const now = findMedia(), playing = now ? !now.paused : ms?.playbackState === 'playing';
          if (playing && plain(ms?.metadata?.title) === plain(title)) break;
          const here = location.pathname === new URL(url, location.origin).pathname && (!head || plain($(head)?.textContent) === plain(title) || Date.now() - from > 1800);
          const el = here && !stillBefore() && (head || Date.now() - opened > 700 || showsTrack()) ? find() : null;
          if (el && SITE.id === 'ytmusic' && playing) break; // the page starts it itself
          // A button that already says "pause" means the page's track is starting: one more press would stop it.
          if (el && /paus|пауз/i.test(el.getAttribute('aria-label') || '')) break;
          if (el) {
            if (el.disabled || el.getAttribute('aria-disabled') === 'true') { if (Date.now() - from > 2000) post({ type: 'unavailable' }); }
            // Spotify turns its button only once the sound starts: a second press before that cancels the first.
            else if (Date.now() - lastPress.at > 3500 || lastPress.url !== url) { lastPress = { at: Date.now(), url }; el.click(); break; }
          }
          await new Promise(r => setTimeout(r, 70));
        }
        break;
      }
      case 'takeover': {
        // "This browser" in Spotify's device list brings the sound here, where Cueflow sets its volume.
        if (SITE.id !== 'spotifyweb') break;
        if (!elsewhere()) { post({ type: 'takeover', done: playerBar() ? 'plays here already' : 'no player bar yet' }); break; }
        const pick = [...document.querySelectorAll('footer button, [data-testid=now-playing-bar] button')].find(b => /пристр|device|устройств|appareil|gerät|dispositivo/i.test(b.getAttribute('aria-label') || ''));
        if (!pick) { post({ type: 'takeover', done: 'no device button' }); break; }
        const rows = () => [...document.querySelectorAll('[data-testid=device-picker-row-sidepanel]')];
        // The button toggles the device list: pressed means it is open already, and a press would close it.
        if (!rows().length && pick.getAttribute('aria-pressed') !== 'true') pick.click();
        let done = 'no row for this browser';
        for (let i = 0; i < 40; i++) {
          const me = rows().find(r => /цей браузер|this (web )?browser|этот браузер|ce navigateur|dieser browser|este navegador/i.test(r.innerText || ''));
          if (me) { me.click(); done = 'pressed'; break; }
          await new Promise(r => setTimeout(r, 100));
        }
        post({ type: 'takeover', done });
        break;
      }
      case 'like':
      case 'unlike': {
        const want = cmd.cmd === 'like';
        if (SITE.liked && SITE.liked() !== want) { if (!want && SITE.unlike) SITE.unlike(); else click(SITE.like()); }
        break;
      }
    }
    schedule();
  };

  window.chrome.webview.addEventListener('message', (e) => {
    const cmd = e.data;
    if (cmd && typeof cmd === 'object' && cmd.cmd) run(cmd).catch(() => { });
  });
})();
""";
}
