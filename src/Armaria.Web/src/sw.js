// The service worker: keeps the app itself on the device
// so it opens with no connection. Not bundled with the app: the build (serviceWorker() in
// vite.config.js) writes it to /sw.js with three constants put in front of this file:
//   VERSION   a hash of every file below; a new build is a new service worker
//   PRECACHE  [path, revision] for every built file it keeps: scripts, styles, icons, the
//             UI font (Source Serif 4) and pdf.js's data files (/pdfjs/)
//   FONTS     the other reading fonts' files, kept only once a book uses them
// Never touched: /api and /covers (the browsing pages are online only; downloads are
// stored by the app itself), and anything from another origin.
//
// Updates are quiet: a new version installs in the background and waits; the browser
// switches to it once every copy of the app is closed, so the next start is the new one
// and nothing ever reloads under the reader. Settings -> About's "Update now" tells it to
// take over at once ('skipWaiting') and loads the page again.
/* global VERSION, PRECACHE, FONTS */

const appCache = `armaria-app-${VERSION}`;
const fontCache = 'armaria-fonts';
const appCachePrefix = 'armaria-app-';

const precached = new Map(PRECACHE);
const fonts = new Set(FONTS);

// The cache key holds the revision, so a file that didn't change between versions is copied
// from the old cache instead of downloaded again.
function cacheKey(path, revision) {
  return `${path}?__rev=${revision}`;
}

self.addEventListener('install', (event) => {
  event.waitUntil(
    (async () => {
      const cache = await caches.open(appCache);
      const queue = [...precached];
      async function next() {
        while (queue.length) {
          const [path, revision] = queue.shift();
          const key = cacheKey(path, revision);
          const kept = await caches.match(key);
          if (kept) {
            await cache.put(key, kept);
            continue;
          }
          const response = await fetch(path, { cache: 'reload' });
          if (!response.ok) {
            throw new Error(`${path}: ${response.status}`);
          }
          await cache.put(key, response);
        }
      }
      // A few at a time; any failure fails the install, which the browser tries again later.
      await Promise.all(Array.from({ length: 6 }, next));
    })(),
  );
});

self.addEventListener('activate', (event) => {
  event.waitUntil(
    (async () => {
      for (const name of await caches.keys()) {
        if (name.startsWith(appCachePrefix) && name !== appCache) {
          await caches.delete(name);
        }
      }
      // Reading fonts this build no longer has (a font package updated).
      const kept = await caches.open(fontCache);
      for (const request of await kept.keys()) {
        if (!fonts.has(new URL(request.url).pathname)) {
          await kept.delete(request);
        }
      }
      await self.clients.claim();
    })(),
  );
});

self.addEventListener('message', (event) => {
  if (event.data === 'skipWaiting') {
    self.skipWaiting();
  }
});

self.addEventListener('fetch', (event) => {
  const request = event.request;
  if (request.method !== 'GET') {
    return;
  }
  const url = new URL(request.url);
  if (url.origin !== self.location.origin || url.pathname.startsWith('/api/') || url.pathname.startsWith('/covers/')) {
    return;
  }
  const revision = precached.get(url.pathname);
  if (revision !== undefined) {
    event.respondWith(fromApp(cacheKey(url.pathname, revision), request));
  } else if (request.mode === 'navigate') {
    // Every app route is index.html; it decides what to show.
    event.respondWith(fromApp(cacheKey('/index.html', precached.get('/index.html')), request));
  } else if (fonts.has(url.pathname)) {
    event.respondWith(readingFont(request));
  }
});

// A kept file; the network only if it has gone missing from the cache.
async function fromApp(key, request) {
  const cache = await caches.open(appCache);
  return (await cache.match(key)) ?? fetch(request);
}

// A reading font: from the cache once it's been used, else fetched and kept.
async function readingFont(request) {
  const cache = await caches.open(fontCache);
  const kept = await cache.match(request);
  if (kept) {
    return kept;
  }
  const response = await fetch(request);
  if (response.ok) {
    await cache.put(request, response.clone());
  }
  return response;
}
