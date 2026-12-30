const ASSETS_CACHE = 'sharpnote-assets-v1';
const SHELL_CACHE = 'sharpnote-shell-v1';
const MANIFEST_KEY = '/__sharpnote_asset_manifest';
const currentAssets = new Set(BUILD_ASSETS);
const SHELL_URLS = [
  '/',
  '/index.html',
  '/manifest.webmanifest',
  '/logo.svg',
  '/theme-init.js',
  '/icons/icon-192.png',
];
const SHELL_PATH_SET = new Set(SHELL_URLS);

const BYPASS_PREFIXES = ['/api/', '/oauth/', '/mcp/', '/health/', '/.well-known/'];

async function installShell() {
  const assets = await caches.open(ASSETS_CACHE);
  const cached = await Promise.all(ENTRY_ASSETS.map((url) => assets.match(url)));
  const missing = ENTRY_ASSETS.filter((_, index) => !cached[index]);
  if (missing.length) await assets.addAll(missing);

  const shell = await caches.open(SHELL_CACHE);
  await shell.addAll(SHELL_URLS);
  await self.skipWaiting();
}

self.addEventListener('install', (event) => {
  event.waitUntil(installShell());
});

async function rotateAssets() {
  const cache = await caches.open(ASSETS_CACHE);
  const manifest = JSON.stringify(BUILD_ASSETS);
  const previous = await cache.match(MANIFEST_KEY);
  if (previous) {
    const saved = await previous.text();
    if (saved === manifest) return;
    const keep = new Set([...BUILD_ASSETS, ...JSON.parse(saved)]);
    const obsolete = (await cache.keys()).filter((request) => {
      const path = new URL(request.url).pathname;
      return path.startsWith('/assets/') && !keep.has(path);
    });
    await Promise.all(obsolete.map((request) => cache.delete(request)));
  }
  await cache.put(MANIFEST_KEY, new Response(manifest));
}

self.addEventListener('activate', (event) => {
  event.waitUntil(rotateAssets().then(() => self.clients.claim()));
});

self.addEventListener('fetch', (event) => {
  const { request } = event;
  if (request.method !== 'GET') {
    return;
  }

  const url = new URL(request.url);
  if (url.origin !== self.location.origin) {
    return;
  }

  if (BYPASS_PREFIXES.some((prefix) => url.pathname.startsWith(prefix))) {
    return;
  }

  if (url.pathname.startsWith('/assets/')) {
    event.respondWith(
      caches.open(ASSETS_CACHE).then(async (cache) => {
        const cached = await cache.match(request);
        if (cached) {
          return cached;
        }
        const response = await fetch(request);
        if (
          currentAssets.has(url.pathname) &&
          response.status === 200 &&
          response.type === 'basic'
        ) {
          event.waitUntil(cache.put(request, response.clone()).catch(() => undefined));
        }
        return response;
      }),
    );
    return;
  }

  if (request.mode === 'navigate') {
    event.respondWith(
      fetch(request).catch(async () => {
        const shell = await caches.open(SHELL_CACHE);
        return (await shell.match('/index.html')) ?? Response.error();
      }),
    );
    return;
  }

  if (SHELL_PATH_SET.has(url.pathname) || url.pathname.startsWith('/icons/')) {
    event.respondWith(
      caches.open(SHELL_CACHE).then(async (cache) => {
        const cached = await cache.match(request);
        const networkFetch = fetch(request)
          .then((response) => {
            if (response.ok && response.type === 'basic') {
              void cache.put(request, response.clone());
            }
            return response;
          })
          .catch(() => cached ?? Response.error());
        return cached ?? networkFetch;
      }),
    );
  }
});
