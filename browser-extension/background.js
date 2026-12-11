// Cueflow Connector: service worker. Bridges music tabs <-> the Cueflow desktop app over Chrome Native Messaging.
// Tabs are only ever controlled in the background: no tab activation, no window focus, ever.
'use strict';

const HOST = 'com.cueflow.bridge';
const tabs = new Map();      // tabId -> { port, state, site }
const pendingPlay = new Map(); // tabId -> { seek }
let native = null;
let retry = 2000;

const browserName = () => {
  const brands = (navigator.userAgentData?.brands || []).map(b => b.brand);
  if (brands.some(b => /Edge/i.test(b))) return 'Edge';
  if (brands.some(b => /Brave/i.test(b))) return 'Brave';
  if (brands.some(b => /Opera/i.test(b))) return 'Opera';
  if (brands.some(b => /Vivaldi/i.test(b))) return 'Vivaldi';
  if (brands.some(b => /Google Chrome/i.test(b))) return 'Chrome';
  return 'Chromium';
};

const send = (msg) => {
  if (!native) return;
  try { native.postMessage(msg); } catch { /* host gone; onDisconnect reconnects */ }
};

function connectNative() {
  try {
    native = chrome.runtime.connectNative(HOST);
  } catch (e) {
    native = null;
    setTimeout(connectNative, retry = Math.min(retry * 2, 60000));
    return;
  }
  native.onMessage.addListener(onNative);
  native.onDisconnect.addListener(() => {
    native = null;
    setTimeout(connectNative, retry = Math.min(retry * 2, 60000));
  });
  retry = 2000;
  send({ type: 'hello', browser: browserName(), version: chrome.runtime.getManifest().version });
  for (const [tabId, t] of tabs) if (t.state) send({ type: 'state', tabId, ...t.state });
}

// ---------- tabs ----------

chrome.runtime.onConnect.addListener((port) => {
  if (port.name !== 'cueflow-tab' || !port.sender?.tab) return;
  const tabId = port.sender.tab.id;
  tabs.set(tabId, { port, state: null });

  port.onMessage.addListener((msg) => {
    const entry = tabs.get(tabId);
    if (!entry) return;
    if (msg.type === 'state') {
      entry.state = msg;
      remember(msg);
      send({ type: 'state', tabId, ...msg });
      const p = pendingPlay.get(tabId);
      if (p && msg.title) {
        pendingPlay.delete(tabId);
        if (p.seek) port.postMessage({ cmd: 'seek', value: p.seek });
        if (!msg.playing) port.postMessage({ cmd: 'play' });
      }
    } else if (msg.type === 'lists' || msg.type === 'lyrics') {
      send({ ...msg, tabId });
    }
  });

  port.onDisconnect.addListener(() => {
    // Navigation inside the site reconnects with the same tabId; only report a close if nobody came back.
    const entry = tabs.get(tabId);
    if (entry?.port === port) {
      tabs.delete(tabId);
      setTimeout(() => { if (!tabs.has(tabId)) send({ type: 'closed', tabId }); }, 1500);
    }
  });
});

// Last track per site, so playback can resume after the tab was closed.
const remember = (s) => {
  if (!s.title) return;
  chrome.storage.local.set({ ['last:' + s.site]: { url: s.url, position: s.position, title: s.title, artist: s.artist, at: Date.now() } });
};

const findTab = (msg) => {
  if (msg.tabId && tabs.has(msg.tabId)) return [msg.tabId, tabs.get(msg.tabId)];
  const list = [...tabs.entries()].filter(([, t]) => t.state && (!msg.site || t.state.site === msg.site));
  return list.find(([, t]) => t.state.playing) || list[0] || [null, null];
};

// Open a URL without ever activating a tab or focusing a window.
async function openInBackground(url, tabId, seek) {
  let id = tabId;
  if (id != null) {
    await chrome.tabs.update(id, { url, active: false }).catch(() => { id = null; });
  }
  if (id == null) {
    const created = await chrome.tabs.create({ url, active: false });
    id = created.id;
  }
  pendingPlay.set(id, { seek: seek || 0 });
}

// ---------- commands from the desktop app ----------

async function onNative(msg) {
  if (msg.type !== 'command') return;
  const [tabId, entry] = findTab(msg);

  switch (msg.cmd) {
    case 'open': // play a track / playlist URL in the background
      await openInBackground(msg.url, msg.reuseTab === false ? null : tabId, 0);
      return;
    case 'resume': { // no tab left for this site: reopen the last track where it stopped
      if (entry) { entry.port.postMessage({ cmd: 'play' }); return; }
      const key = 'last:' + msg.site;
      const saved = (await chrome.storage.local.get(key))[key];
      if (saved?.url) await openInBackground(saved.url, null, saved.position);
      return;
    }
    default:
      if (entry) entry.port.postMessage({ cmd: msg.cmd, value: msg.value });
      else if (msg.cmd === 'play' && msg.site) onNative({ type: 'command', cmd: 'resume', site: msg.site });
  }
}

// Keep the bridge alive across service-worker restarts.
chrome.alarms.create('cueflow-keepalive', { periodInMinutes: 1 });
chrome.alarms.onAlarm.addListener(() => { if (!native) connectNative(); });
chrome.runtime.onStartup.addListener(connectNative);
chrome.runtime.onInstalled.addListener(connectNative);
connectNative();
