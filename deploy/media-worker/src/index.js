const MEDIA_GET_PATTERN = /^\/api\/media\/([0-9a-f-]{36})$/i;
const PRONUNCIATION_AUDIO_PATTERN = /^\/api\/pronunciations\/([^/]+)\/audio$/i;

function parseRangeHeader(header, totalSize) {
  if (!header || !header.startsWith('bytes=') || totalSize <= 0) {
    return null;
  }

  const spec = header.slice(6).split(',')[0]?.trim();
  if (!spec) {
    return null;
  }

  const dash = spec.indexOf('-');
  if (dash < 0) {
    return null;
  }

  const startText = spec.slice(0, dash).trim();
  const endText = spec.slice(dash + 1).trim();

  if (startText === '' && endText !== '') {
    const suffix = Number.parseInt(endText, 10);
    if (!Number.isFinite(suffix) || suffix <= 0) return null;
    const length = Math.min(suffix, totalSize);
    return { offset: totalSize - length, length };
  }

  const start = Number.parseInt(startText, 10);
  if (!Number.isFinite(start) || start < 0 || start >= totalSize) return null;
  const end = endText === '' ? totalSize - 1 : Number.parseInt(endText, 10);
  if (!Number.isFinite(end) || end < start) return null;
  const clampedEnd = Math.min(end, totalSize - 1);
  return { offset: start, length: clampedEnd - start + 1 };
}

async function streamFromR2(env, request, meta, cacheControl) {
  const etag = `"${meta.sha256}"`;
  const rangeHeader = request.headers.get('Range');
  const range = meta.sizeBytes > 0 ? parseRangeHeader(rangeHeader, meta.sizeBytes) : null;

  const object = range
    ? await env.MEDIA_BUCKET.get(meta.storageKey, { range })
    : await env.MEDIA_BUCKET.get(meta.storageKey);

  if (!object) {
    return new Response(null, { status: 404, headers: { 'Cache-Control': 'no-store' } });
  }

  const headers = new Headers();
  headers.set('Content-Type', meta.contentType || object.httpMetadata?.contentType || 'application/octet-stream');
  headers.set('ETag', etag);
  headers.set('Cache-Control', cacheControl);
  headers.set('Accept-Ranges', 'bytes');
  headers.set('X-Content-Type-Options', 'nosniff');

  if (range) {
    const end = range.offset + range.length - 1;
    headers.set('Content-Range', `bytes ${range.offset}-${end}/${meta.sizeBytes}`);
    headers.set('Content-Length', String(range.length));
    return new Response(object.body, { status: 206, headers });
  }

  headers.set('Content-Length', String(object.size));
  return new Response(object.body, { status: 200, headers });
}

async function handleNotebookMedia(request, env, mediaId) {
  const authUrl = `${env.API_ORIGIN.replace(/\/+$/, '')}/api/media/${mediaId}/authorize`;
  const authHeaders = new Headers();
  authHeaders.set('X-Media-Worker-Key', env.MEDIA_WORKER_KEY);

  for (const name of ['Authorization', 'X-Notebook-Code', 'If-None-Match']) {
    const value = request.headers.get(name);
    if (value) {
      authHeaders.set(name, value);
    }
  }

  const authResponse = await fetch(authUrl, { method: 'GET', headers: authHeaders });
  if (authResponse.status === 304) {
    const headers = new Headers({ 'Cache-Control': 'private, no-cache' });
    const etag = authResponse.headers.get('ETag');
    if (etag) headers.set('ETag', etag);
    return new Response(null, { status: 304, headers });
  }

  if (!authResponse.ok) {
    return new Response(authResponse.body, {
      status: authResponse.status,
      headers: {
        'Content-Type': authResponse.headers.get('Content-Type') ?? 'application/problem+json',
        'Cache-Control': 'no-store',
      },
    });
  }

  const meta = await authResponse.json();
  const response = await streamFromR2(env, request, meta, 'private, no-cache');
  if (response.ok) response.headers.set('X-SharpNote-Media', 'worker');
  return response;
}

async function handlePronunciationAudio(request, env, ctx, wordSegment) {
  const isRangeRequest = request.headers.has('Range');
  const cache = caches.default;
  const cacheKey = new Request(request.url, { method: 'GET' });

  if (!isRangeRequest) {
    const cached = await cache.match(cacheKey);
    if (cached) {
      return cached;
    }
  }

  const authUrl = `${env.API_ORIGIN.replace(/\/+$/, '')}/api/pronunciations/${wordSegment}/audio/authorize`;
  const authResponse = await fetch(authUrl, {
    method: 'GET',
    headers: { 'X-Media-Worker-Key': env.MEDIA_WORKER_KEY },
  });

  if (!authResponse.ok) {
    return new Response(authResponse.body, {
      status: authResponse.status,
      headers: {
        'Content-Type': authResponse.headers.get('Content-Type') ?? 'application/problem+json',
        'Cache-Control': 'no-store',
      },
    });
  }

  const meta = await authResponse.json();
  const response = await streamFromR2(env, request, meta, 'public, max-age=31536000, immutable');

  if (!isRangeRequest && response.status === 200) {
    ctx.waitUntil(cache.put(cacheKey, response.clone()));
  }

  return response;
}

export default {
  async fetch(request, env, ctx) {
    if (request.method !== 'GET') {
      return fetch(request);
    }

    const url = new URL(request.url);
    const mediaMatch = MEDIA_GET_PATTERN.exec(url.pathname);
    if (mediaMatch) {
      return handleNotebookMedia(request, env, mediaMatch[1]);
    }

    const pronunciationMatch = PRONUNCIATION_AUDIO_PATTERN.exec(url.pathname);
    if (pronunciationMatch) {
      return handlePronunciationAudio(request, env, ctx, pronunciationMatch[1]);
    }

    return fetch(request);
  },
};
