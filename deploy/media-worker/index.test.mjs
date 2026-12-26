import assert from 'node:assert/strict';
import { test } from 'node:test';
import worker from './src/index.js';

const id = '12345678-1234-4000-8000-123456789abc';
const media = `/api/media/${id}`;
const audio = '/api/pronunciations/hello/audio';
const meta = { storageKey: 'audio/key', contentType: 'audio/mpeg', sizeBytes: 6, sha256: 'abc' };

function setup(t) {
  const env = {
    API_ORIGIN: 'https://api.example.com/',
    MEDIA_WORKER_KEY: 'fixture',
    MEDIA_BUCKET: {
      get: t.mock.fn(async (key, { range } = {}) => {
        assert.equal(key, meta.storageKey);
        const body = range ? 'abcdef'.slice(range.offset, range.offset + range.length) : 'abcdef';
        return { body, size: 6 };
      }),
    },
  };
  const origin = t.mock.method(globalThis, 'fetch', async () => Response.json(meta));
  const cache = { match: t.mock.fn(), put: t.mock.fn(async () => {}) };
  const previous = globalThis.caches;
  globalThis.caches = { default: cache };
  t.after(() => {
    if (previous === undefined) delete globalThis.caches;
    else globalThis.caches = previous;
  });
  const ctx = { waitUntil: t.mock.fn() };
  const get = (path, headers) => worker.fetch(new Request(`https://note.example.com${path}`, { headers }), env, ctx);
  return { get, origin, storage: env.MEDIA_BUCKET.get, cache, ctx, env };
}

test('authorizes every private read and does not trust client worker keys or forward cookies', async (t) => {
  const { get, origin, cache, storage } = setup(t);
  const headers = { Authorization: 'Bearer token', 'X-Notebook-Code': 'code', 'X-Media-Worker-Key': 'fake', Cookie: 'private' };
  const response = await get(media, headers);
  const [url, options] = origin.mock.calls[0].arguments;
  assert.equal(url, `https://api.example.com${media}/authorize`);
  assert.deepEqual(Object.fromEntries(options.headers), {
    authorization: 'Bearer token', 'x-notebook-code': 'code', 'x-media-worker-key': 'fixture',
  });
  assert.equal(response.status, 200);
  assert.equal(response.headers.get('X-SharpNote-Media'), 'worker');
  assert.equal(response.headers.get('Cache-Control'), 'private, no-cache');
  assert.equal(response.headers.get('ETag'), '"abc"');
  assert.equal(response.headers.get('Content-Type'), 'audio/mpeg');
  assert.equal(await response.text(), 'abcdef');
  origin.mock.mockImplementation(async () => new Response('denied', { status: 403 }));
  const denied = await get(media, headers);
  assert.equal(denied.status, 403);
  assert.equal(denied.headers.get('Cache-Control'), 'no-store');
  assert.equal(origin.mock.callCount(), 2);
  assert.equal(storage.mock.callCount(), 1);
  assert.equal(cache.match.mock.callCount() + cache.put.mock.callCount(), 0);
});

for (const [range, content, first, last] of [
  ['0-0', 'a', 0, 0], ['1-3', 'bcd', 1, 3], ['3-', 'def', 3, 5], ['-2', 'ef', 4, 5], ['4-99', 'ef', 4, 5],
]) {
  test(`streams bytes=${range} from R2`, async (t) => {
    const { get, storage } = setup(t);
    const response = await get(media, { Range: `bytes=${range}` });
    assert.equal(response.status, 206);
    assert.equal(response.headers.get('X-SharpNote-Media'), 'worker');
    assert.equal(response.headers.get('Content-Range'), `bytes ${first}-${last}/6`);
    assert.equal(response.headers.get('Content-Length'), String(content.length));
    assert.deepEqual(storage.mock.calls[0].arguments[1].range, { offset: first, length: content.length });
    assert.equal(await response.text(), content);
  });
}

test('forwards validators and returns an authorized 304 without reading storage', async (t) => {
  const { get, origin, storage } = setup(t);
  origin.mock.mockImplementation(async () => new Response(null, { status: 304, headers: { ETag: '"abc"' } }));
  const response = await get(media, { 'If-None-Match': '"abc"' });
  assert.equal(origin.mock.calls[0].arguments[1].headers.get('If-None-Match'), '"abc"');
  assert.equal(response.status, 304);
  assert.equal(response.headers.get('ETag'), '"abc"');
  assert.equal(response.headers.get('Cache-Control'), 'private, no-cache');
  assert.equal(storage.mock.callCount(), 0);
});

test('origin outage does not read R2 or cache errors', async (t) => {
  const { get, origin, storage, cache } = setup(t);
  origin.mock.mockImplementation(async () => new Response('unavailable', { status: 503 }));
  for (const path of [media, audio]) {
    const response = await get(path);
    assert.equal(response.status, 503);
    assert.equal(response.headers.get('Cache-Control'), 'no-store');
  }
  assert.equal(storage.mock.callCount() + cache.put.mock.callCount(), 0);
});

test('missing objects stay uncached and a later pronunciation read succeeds after restoration', async (t) => {
  const { get, origin, storage, cache, ctx } = setup(t);
  for (const path of [media, audio]) {
    storage.mock.mockImplementationOnce(async () => null);
    const response = await get(path);
    assert.equal(response.status, 404);
    assert.equal(response.headers.get('Cache-Control'), 'no-store');
  }
  assert.equal(cache.put.mock.callCount(), 0);
  const restored = await get(audio);
  const [url, options] = origin.mock.calls.at(-1).arguments;
  assert.equal(url, `https://api.example.com${audio}/authorize`);
  assert.deepEqual(options.headers, { 'X-Media-Worker-Key': 'fixture' });
  assert.equal(await restored.text(), 'abcdef');
  assert.equal(restored.headers.get('Cache-Control'), 'public, max-age=31536000, immutable');
  assert.equal(ctx.waitUntil.mock.callCount(), 1);
  const [key, cached] = cache.put.mock.calls[0].arguments;
  assert.equal(key.url, `https://note.example.com${audio}`);
  cache.match.mock.mockImplementation(async () => cached);
  assert.equal(await (await get(audio)).text(), 'abcdef');
  assert.equal(origin.mock.callCount(), 3);
  assert.equal((await get(audio, { Range: 'bytes=1-2' })).status, 206);
  assert.equal(origin.mock.callCount(), 4);
  assert.equal(cache.put.mock.callCount(), 1);
});

test('passes unrelated paths and writes to the origin unchanged', async (t) => {
  const { origin, env, ctx, storage } = setup(t);
  for (const [path, method] of [[media, 'DELETE'], [`${media}/authorize`, 'GET'], ['/api/media/upload', 'POST']]) {
    const request = new Request(`https://note.example.com${path}`, { method });
    await worker.fetch(request, env, ctx);
    assert.deepEqual(origin.mock.calls.at(-1).arguments, [request]);
  }
  assert.equal(storage.mock.callCount(), 0);
});
