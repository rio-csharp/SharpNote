// @vitest-environment node
import { readFileSync } from 'node:fs';
import { runInNewContext } from 'node:vm';
import { expect, it, vi } from 'vitest';

import config from './vite.config';

const worker = readFileSync(new URL('./sw.js', import.meta.url), 'utf8');
const origin = 'https://notes.example';

function startWorker(entries, assets, entryAssets = [], shellEntries = new Map()) {
  const path = (request) => (typeof request === 'string' ? request : new URL(request.url).pathname);
  const makeCache = (store) => ({
    keys: async () => Array.from(store.keys(), (name) => new Request(origin + name)),
    match: async (request) => store.get(path(request))?.clone(),
    delete: async (request) => store.delete(path(request)),
    put: async (request, response) => store.set(path(request), response),
    addAll: vi.fn(async (urls) => {
      for (const url of urls) store.set(url, new Response(url));
    }),
  });
  const cache = makeCache(entries);
  const shell = makeCache(shellEntries);
  const skipWaiting = vi.fn();
  const listeners = {};
  const fetch = vi.fn(async () => new Response('network'));
  runInNewContext(worker, {
    BUILD_ASSETS: assets,
    ENTRY_ASSETS: entryAssets,
    URL,
    Response,
    fetch,
    caches: { open: async (name) => (name === 'sharpnote-assets-v1' ? cache : shell) },
    self: {
      skipWaiting,
      location: { origin },
      clients: { claim: vi.fn() },
      addEventListener: (name, listener) => {
        listeners[name] = listener;
      },
    },
  });
  return {
    install: () => new Promise((resolve) => listeners.install({ waitUntil: resolve })),
    addAssets: cache.addAll,
    skipWaiting,
    navigate: () =>
      new Promise((resolve) => {
        listeners.fetch({
          request: { method: 'GET', url: origin + '/notes', mode: 'navigate' },
          respondWith: resolve,
        });
      }),
    activate: () => new Promise((resolve) => listeners.activate({ waitUntil: resolve })),
    read: (name) =>
      new Promise((resolve) => {
        listeners.fetch({
          request: new Request(origin + name),
          respondWith: resolve,
          waitUntil: vi.fn(),
        });
      }),
    fetch,
  };
}

it('precaches static JS and CSS from the build graph, but not dynamic imports', () => {
  const plugin = config.plugins.find((item) => item.name === 'sharpnote-service-worker');
  const chunk = (name, imports = [], css = []) => ({
    type: 'chunk',
    fileName: name,
    imports,
    viteMetadata: { importedCss: new Set(css) },
  });
  const bundle = {
    'assets/main.js': {
      ...chunk('assets/main.js', ['assets/vendor.js'], ['assets/main.css']),
      isEntry: true,
      dynamicImports: ['assets/editor.js'],
    },
    'assets/vendor.js': chunk('assets/vendor.js', ['assets/shared.js'], ['assets/vendor.css']),
    'assets/shared.js': chunk('assets/shared.js', ['assets/vendor.js']),
    'assets/editor.js': chunk('assets/editor.js', [], ['assets/editor.css']),
    'assets/main.css': { type: 'asset' },
    'assets/vendor.css': { type: 'asset' },
    'assets/editor.css': { type: 'asset' },
  };
  const emitFile = vi.fn();
  plugin.generateBundle.call({ emitFile }, {}, bundle);
  const { source } = emitFile.mock.calls[0][0];
  const { entries, assets } = runInNewContext(
    `${source}\n({ entries: ENTRY_ASSETS, assets: BUILD_ASSETS })`,
    {
      self: { addEventListener: vi.fn() },
    },
  );
  expect(entries).toEqual([
    '/assets/main.css',
    '/assets/main.js',
    '/assets/shared.js',
    '/assets/vendor.css',
    '/assets/vendor.js',
  ]);
  expect(assets).toContain('/assets/editor.js');
  expect(assets).toContain('/assets/editor.css');
});

it('fills missed entry files on upgrade and reuses shared assets for offline startup', async () => {
  const entries = new Map([['/assets/vendor.js', new Response('vendor')]]);
  const old = startWorker(entries, ['/assets/old.js', '/assets/vendor.js']);
  await old.activate();
  old.fetch.mockResolvedValueOnce({ status: 200, type: 'basic', clone: () => new Response('new') });
  await old.read('/assets/new.js');
  expect(entries.has('/assets/new.js')).toBe(false);
  const entry = ['/assets/new.js', '/assets/new.css', '/assets/vendor.js'];
  const next = startWorker(entries, [...entry, '/assets/editor.js'], entry);
  await next.install();
  await next.activate();
  expect(next.addAssets).toHaveBeenCalledWith(['/assets/new.js', '/assets/new.css']);
  expect(next.skipWaiting).toHaveBeenCalledOnce();
  expect(entries.has('/assets/editor.js')).toBe(false);
  next.fetch.mockRejectedValue(new Error('offline'));
  expect(await (await next.navigate()).text()).toBe('/index.html');
  for (const url of entry) expect((await next.read(url)).ok).toBe(true);
  expect(next.fetch).toHaveBeenCalledOnce();
});

it('retains the installed offline shell when a newer build cannot finish installation', async () => {
  const shell = new Map([['/index.html', new Response('old shell')]]);
  const entries = new Map();
  const old = startWorker(entries, ['/assets/old.js'], [], shell);
  old.fetch.mockResolvedValueOnce({
    ok: true,
    type: 'basic',
    clone: () => new Response('new shell'),
  });
  await old.navigate();
  const next = startWorker(entries, ['/assets/new.js'], ['/assets/new.js'], shell);
  next.addAssets.mockRejectedValueOnce(new Error('missing entry'));
  await expect(next.install()).rejects.toThrow('missing entry');
  expect(next.skipWaiting).not.toHaveBeenCalled();
  old.fetch.mockRejectedValue(new Error('offline'));
  expect(await (await old.navigate()).text()).toBe('old shell');
});

it('keeps shared chunks and the previous build, then removes obsolete chunks on the next update', async () => {
  const entries = new Map([['/assets/legacy.js', new Response('legacy')]]);
  await startWorker(entries, ['/assets/a.js', '/assets/shared.js']).activate();
  expect(entries.has('/assets/legacy.js')).toBe(true);
  entries.set('/assets/a.js', new Response('a'));
  entries.set('/assets/shared.js', new Response('shared'));
  const second = startWorker(entries, ['/assets/b.js']);
  await second.activate();
  await second.activate();
  expect(entries.has('/assets/legacy.js')).toBe(false);
  expect(await (await second.read('/assets/a.js')).text()).toBe('a');
  expect(second.fetch).not.toHaveBeenCalled();
  entries.set('/assets/b.js', new Response('b'));
  await startWorker(entries, ['/assets/c.js', '/assets/shared.js']).activate();
  expect(entries.has('/assets/a.js')).toBe(false);
  expect(entries.has('/assets/b.js')).toBe(true);
  expect(entries.has('/assets/shared.js')).toBe(true);
});

it('does not repopulate removed versions or store failed requests', async () => {
  const entries = new Map();
  const worker = startWorker(entries, ['/assets/current.js']);
  await worker.activate();
  const basic = (status) => ({ status, type: 'basic', clone: () => new Response('cached') });
  worker.fetch
    .mockResolvedValueOnce(basic(200))
    .mockResolvedValueOnce(basic(404))
    .mockResolvedValueOnce(basic(200));
  await worker.read('/assets/old.js');
  await worker.read('/assets/current.js');
  expect(entries.has('/assets/old.js')).toBe(false);
  expect(entries.has('/assets/current.js')).toBe(false);
  await worker.read('/assets/current.js');
  expect(entries.has('/assets/current.js')).toBe(true);
});
