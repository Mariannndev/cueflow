// Cueflow Connector: isolated-world bridge between the page script (main.js) and the service worker.
(() => {
  'use strict';
  let port = null;

  const connect = () => {
    try {
      port = chrome.runtime.connect({ name: 'cueflow-tab' });
    } catch {
      port = null; // extension reloaded: this page needs a refresh
      return;
    }
    port.onMessage.addListener((cmd) => window.postMessage({ __cueflow: 'to-page', cmd }, location.origin));
    // The service worker can restart; reconnect so control keeps working in long sessions.
    port.onDisconnect.addListener(() => { port = null; setTimeout(connect, 1000); });
  };
  connect();

  window.addEventListener('message', (e) => {
    if (e.source !== window || !e.data || e.data.__cueflow !== 'to-ext') return;
    try { port?.postMessage(e.data.msg); } catch { /* reconnecting */ }
  });
})();
