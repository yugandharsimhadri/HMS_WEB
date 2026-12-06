// Sivayaan HMS service worker.
//
// It exists so Chrome and Edge offer "Install" and the app opens in its own window. It caches
// one thing only - the offline page and its icon - and serves it when a page load fails for
// want of a network. Nothing else is cached: no app files (each deploy is picked up straight
// away, the same as in a browser tab) and never any API response (patient data stays on the
// server, and a stale bill or queue is never shown).
//
// Bump VERSION when offline.html changes; the old cache is dropped on activation.
const VERSION = 'v1';
const CACHE = `hms-offline-${VERSION}`;
const OFFLINE_URL = '/offline.html';

self.addEventListener('install', (event) => {
  event.waitUntil(
    caches.open(CACHE)
      .then((cache) => cache.addAll([new Request(OFFLINE_URL, { cache: 'reload' }), '/icons/icon-192.png']))
      .then(() => self.skipWaiting()),
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys()
      .then((keys) => Promise.all(keys.filter((k) => k.startsWith('hms-offline-') && k !== CACHE).map((k) => caches.delete(k))))
      .then(() => self.clients.claim()),
  );
});

self.addEventListener('fetch', (event) => {
  const { request } = event;

  // Page loads only. Everything else - scripts, styles, the API - goes to the network exactly
  // as if there were no service worker.
  if (request.mode !== 'navigate') return;

  event.respondWith(
    fetch(request).catch(async () => (await caches.match(OFFLINE_URL)) ?? Response.error()),
  );
});
