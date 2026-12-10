import type { AuthSessionResponse, UserProfileResponse } from '../api';
import { sessionRefresher } from '../auth/session-refresher';
import { tokenStorage } from '../auth/token-storage';
import { httpClient, setLocationReaderForTest, setSessionExpiredHandler } from './http-client';

const USER: UserProfileResponse = {
  id: '01930000-0000-7000-8000-000000000000',
  userName: 'rio',
  email: 'rio@example.com',
  displayName: 'Rio',
  createdAtUtc: '2026-11-22T00:00:00+00:00',
};

const STALE = '2020-01-01T00:00:00+00:00';
const LATER = '2099-01-01T00:00:00+00:00';

const EXPIRED: AuthSessionResponse = {
  user: USER,
  accessToken: 'expired',
  accessTokenExpiresAtUtc: STALE,
  refreshToken: 'refresh',
  refreshTokenExpiresAtUtc: LATER,
};

const FRESH: AuthSessionResponse = {
  ...EXPIRED,
  accessToken: 'fresh',
  accessTokenExpiresAtUtc: LATER,
};

const OTHER: AuthSessionResponse = {
  ...FRESH,
  user: { ...USER, id: '01930000-0000-7000-8000-000000000001', userName: 'ada' },
  accessToken: 'other',
  refreshToken: 'other-refresh',
};

interface PendingFetch {
  url: string;
  headers: Record<string, string>;
  body: unknown;
  resolve: (response: Response) => void;
}

function jsonResponse(data: unknown, status = 200): Response {
  const body = data === null || data === undefined ? null : JSON.stringify(data);
  return new Response(body, {
    status,
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
  });
}

describe('httpClient', () => {
  let pending: PendingFetch[];
  let expiredRedirects: string[];
  let currentPath: string;

  beforeEach(() => {
    localStorage.clear();
    tokenStorage.resetForTest();
    sessionRefresher.resetForTest();
    pending = [];
    expiredRedirects = [];
    currentPath = '/';

    setLocationReaderForTest(() => ({ pathname: currentPath, url: currentPath }));
    setSessionExpiredHandler((returnUrl) => expiredRedirects.push(returnUrl));

    vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      const headers = (init?.headers ?? {}) as Record<string, string>;
      const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as unknown) : undefined;
      return new Promise<Response>((resolve) => {
        pending.push({ url, headers, body, resolve });
      });
    });
  });

  afterEach(() => {
    vi.restoreAllMocks();
    setLocationReaderForTest(null);
    setSessionExpiredHandler(null);
  });

  async function nextRequest(url: string): Promise<PendingFetch> {
    for (let attempt = 0; attempt < 20; attempt += 1) {
      const index = pending.findIndex((item) => item.url === url);
      if (index !== -1) {
        return pending.splice(index, 1)[0]!;
      }
      await new Promise((resolve) => setTimeout(resolve, 0));
    }
    throw new Error(`Nothing was sent to ${url}.`);
  }

  it('attaches the access token to api requests only', async () => {
    tokenStorage.save(FRESH);
    const apiCall = httpClient.get('/api/auth/me');
    const assetCall = httpClient.get('/logo.svg');

    const apiRequest = await nextRequest('/api/auth/me');
    expect(apiRequest.headers['Authorization']).toBe('Bearer fresh');
    apiRequest.resolve(jsonResponse(USER));

    const assetRequest = await nextRequest('/logo.svg');
    expect(assetRequest.headers['Authorization']).toBeUndefined();
    assetRequest.resolve(jsonResponse(''));

    await Promise.all([apiCall, assetCall]);
  });

  it('renews an already expired access token before sending', async () => {
    tokenStorage.save(EXPIRED);
    const call = httpClient.get('/api/auth/me');

    (await nextRequest('/api/auth/refresh')).resolve(
      jsonResponse({ ...EXPIRED, accessToken: 'renewed' }),
    );

    const request = await nextRequest('/api/auth/me');
    expect(request.headers['Authorization']).toBe('Bearer renewed');
    request.resolve(jsonResponse(USER));

    await expect(call).resolves.toEqual(USER);
  });

  it('refreshes once and replays the failed request', async () => {
    tokenStorage.save(FRESH);
    const call = httpClient.get('/api/auth/me');

    (await nextRequest('/api/auth/me')).resolve(jsonResponse(null, 401));

    const refresh = await nextRequest('/api/auth/refresh');
    expect(refresh.body).toEqual({ refreshToken: 'refresh' });
    refresh.resolve(jsonResponse({ ...FRESH, accessToken: 'renewed' }));

    const replay = await nextRequest('/api/auth/me');
    expect(replay.headers['Authorization']).toBe('Bearer renewed');
    replay.resolve(jsonResponse(USER));

    await expect(call).resolves.toEqual(USER);
  });

  it('does not refresh again when the replay is rejected too', async () => {
    tokenStorage.save(FRESH);
    const call = httpClient.get('/api/auth/me');

    (await nextRequest('/api/auth/me')).resolve(jsonResponse(null, 401));
    (await nextRequest('/api/auth/refresh')).resolve(
      jsonResponse({ ...FRESH, accessToken: 'renewed' }),
    );
    (await nextRequest('/api/auth/me')).resolve(jsonResponse(null, 401));

    await expect(call).rejects.toBeTruthy();
    expect(pending.filter((item) => item.url === '/api/auth/refresh')).toHaveLength(0);
  });

  it('sends the visitor to the login page when renewal fails on a protected page', async () => {
    currentPath = '/notes';
    tokenStorage.save(FRESH);

    const call = httpClient.get('/api/auth/me');
    (await nextRequest('/api/auth/me')).resolve(jsonResponse(null, 401));
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));

    await expect(call).rejects.toBeTruthy();
    expect(expiredRedirects).toEqual(['/notes']);
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('leaves a visitor on a public page when renewal fails', async () => {
    currentPath = '/';
    tokenStorage.save(FRESH);

    const call = httpClient.get('/api/auth/me');
    (await nextRequest('/api/auth/me')).resolve(jsonResponse(null, 401));
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));

    await expect(call).rejects.toBeTruthy();
    expect(expiredRedirects).toEqual([]);
  });

  it('keeps the visitor signed in when renewal fails without rejecting the token', async () => {
    currentPath = '/notes';
    tokenStorage.save(FRESH);

    const call = httpClient.get('/api/auth/me');
    (await nextRequest('/api/auth/me')).resolve(jsonResponse(null, 401));
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 503));

    await expect(call).rejects.toBeTruthy();
    expect(tokenStorage.isAuthenticated()).toBe(true);
    expect(expiredRedirects).toEqual([]);
  });

  it('sends nothing when the renewal made before sending answered for another session', async () => {
    tokenStorage.save(EXPIRED);
    const call = httpClient.get('/api/auth/me').then(
      () => 'resolved',
      () => 'rejected',
    );

    const refresh = await nextRequest('/api/auth/refresh');
    tokenStorage.save(OTHER);
    refresh.resolve(jsonResponse({ ...EXPIRED, accessToken: 'renewed', refreshToken: 'rotated' }));

    await expect(call).resolves.toBe('rejected');
    expect(pending.filter((item) => item.url === '/api/auth/me')).toHaveLength(0);
    expect(tokenStorage.accessToken()).toBe('other');

    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: 'rotated' });
    expect(revoke.headers['Authorization']).toBeUndefined();
    revoke.resolve(jsonResponse(null, 204));
  });

  it('sends nothing when the renewal made before sending ended the session', async () => {
    currentPath = '/notes';
    tokenStorage.save(EXPIRED);

    const call = httpClient.get('/api/auth/me').then(
      () => 'resolved',
      () => 'rejected',
    );
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));

    await expect(call).resolves.toBe('rejected');
    expect(pending.filter((item) => item.url === '/api/auth/me')).toHaveLength(0);
    expect(expiredRedirects).toEqual(['/notes']);
  });

  it('renews once per request when the renewal made before sending fails', async () => {
    currentPath = '/notes';
    tokenStorage.save(EXPIRED);

    const call = httpClient.get('/api/auth/me').then(
      () => 'resolved',
      () => 'rejected',
    );
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 503));

    const request = await nextRequest('/api/auth/me');
    expect(request.headers['Authorization']).toBe('Bearer expired');
    request.resolve(jsonResponse(null, 401));

    await expect(call).resolves.toBe('rejected');
    expect(pending.filter((item) => item.url === '/api/auth/refresh')).toHaveLength(0);
    expect(tokenStorage.isAuthenticated()).toBe(true);
    expect(tokenStorage.accessToken()).toBe('expired');
    expect(expiredRedirects).toEqual([]);
  });

  it('sends requests with auth: none without a token and without renewing', async () => {
    tokenStorage.save(EXPIRED);
    const urls = ['/api/auth/login', '/api/auth/register', '/api/auth/refresh', '/api/auth/logout'];
    const calls = urls.map((url) => httpClient.post(url, {}, { auth: 'none' }));

    for (const url of urls) {
      const request = await nextRequest(url);
      expect(request.headers['Authorization']).toBeUndefined();
      request.resolve(jsonResponse(null, 200));
    }

    await Promise.all(calls);
    expect(pending.filter((item) => item.url === '/api/auth/refresh')).toHaveLength(0);
  });

  it('does not renew a session while revoking it', async () => {
    tokenStorage.save(EXPIRED);
    const call = httpClient.post(
      '/api/auth/logout',
      { refreshToken: 'refresh' },
      { auth: 'none' },
    );

    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.headers['Authorization']).toBeUndefined();
    revoke.resolve(jsonResponse(null, 401));

    await expect(call).rejects.toBeTruthy();
    expect(pending.filter((item) => item.url === '/api/auth/refresh')).toHaveLength(0);
    expect(tokenStorage.isAuthenticated()).toBe(true);
  });

  it('does not replay a failed request for the session that replaced it', async () => {
    tokenStorage.save(FRESH);
    const call = httpClient.get('/api/auth/me');

    (await nextRequest('/api/auth/me')).resolve(jsonResponse(null, 401));
    const refresh = await nextRequest('/api/auth/refresh');

    tokenStorage.save(OTHER);
    refresh.resolve(jsonResponse({ ...FRESH, accessToken: 'renewed', refreshToken: 'rotated' }));

    await expect(call).rejects.toBeTruthy();
    expect(pending.filter((item) => item.url === '/api/auth/me')).toHaveLength(0);
    expect(tokenStorage.accessToken()).toBe('other');

    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: 'rotated' });
    revoke.resolve(jsonResponse(null, 204));
  });

  it('does not refresh twice when proactive renewal succeeds and the request still answers 401', async () => {
    tokenStorage.save(EXPIRED);
    const call = httpClient.get('/api/auth/me');

    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(FRESH));
    (await nextRequest('/api/auth/me')).resolve(jsonResponse(null, 401));

    await expect(call).rejects.toBeTruthy();
    expect(pending.filter((item) => item.url === '/api/auth/refresh')).toHaveLength(0);
  });

  it('throws AbortError rather than HttpError(0) when the session ends during proactive renewal', async () => {
    currentPath = '/';
    tokenStorage.save(EXPIRED);

    const call = httpClient.get('/api/notebooks');
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));

    await expect(call).rejects.toMatchObject({ name: 'AbortError' });
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('loads /api/notebooks/public without renewing even when only a refresh token is stored', async () => {
    localStorage.setItem(
      'sharpnote.session',
      JSON.stringify({
        version: 3,
        revision: 1,
        sessionId: 'session-1',
        refresh: { refreshToken: 'refresh', refreshTokenExpiresAtUtc: LATER },
      }),
    );
    tokenStorage.resetForTest();

    const call = httpClient.get<{ items: unknown[] }>('/api/notebooks/public', { auth: 'none' });
    const request = await nextRequest('/api/notebooks/public');
    expect(request.headers['Authorization']).toBeUndefined();
    request.resolve(jsonResponse({ items: [] }));

    await expect(call).resolves.toEqual({ items: [] });
    expect(pending.filter((item) => item.url === '/api/auth/refresh')).toHaveLength(0);
  });

  it('falls back to anonymous GET on by-url notebooks when reload renewal hits 429 or 5xx', async () => {
    localStorage.setItem(
      'sharpnote.session',
      JSON.stringify({
        version: 3,
        revision: 1,
        sessionId: 'session-1',
        refresh: { refreshToken: 'refresh', refreshTokenExpiresAtUtc: LATER },
      }),
    );
    tokenStorage.resetForTest();

    const call = httpClient.get<{ title: string }>('/api/notebooks/by-url/ada/notes', {
      auth: 'optional',
    });
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 429));

    const request = await nextRequest('/api/notebooks/by-url/ada/notes');
    expect(request.headers['Authorization']).toBeUndefined();
    request.resolve(jsonResponse({ title: 'Public Notes' }));

    await expect(call).resolves.toEqual({ title: 'Public Notes' });
  });

  it('sends the bearer token when reading a by-url notebook whose slug is access-code', async () => {
    tokenStorage.save(FRESH);

    const readCall = httpClient.get<{ title: string }>('/api/notebooks/by-url/ada/access-code', {
      auth: 'optional',
    });
    const readReq = await nextRequest('/api/notebooks/by-url/ada/access-code');
    expect(readReq.headers['Authorization']).toBe('Bearer fresh');
    readReq.resolve(jsonResponse({ title: 'Private Notes' }));
    await expect(readCall).resolves.toEqual({ title: 'Private Notes' });

    const verifyCall = httpClient.post(
      '/api/notebooks/by-url/ada/access-code/access-code',
      { code: 'secret' },
      { auth: 'none' },
    );
    const verifyReq = await nextRequest('/api/notebooks/by-url/ada/access-code/access-code');
    expect(verifyReq.headers['Authorization']).toBeUndefined();
    verifyReq.resolve(jsonResponse(null, 204));
    await expect(verifyCall).resolves.toBeUndefined();
  });

  it('falls back to anonymous GET on by-url notebooks when renewal returns 401 and clears the session', async () => {
    currentPath = '/u/ada/notes';
    tokenStorage.save(EXPIRED);

    const call = httpClient.get<{ title: string }>('/api/notebooks/by-url/ada/notes', {
      auth: 'optional',
    });
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));

    const request = await nextRequest('/api/notebooks/by-url/ada/notes');
    expect(request.headers['Authorization']).toBeUndefined();
    request.resolve(jsonResponse({ title: 'Public Notes' }));

    await expect(call).resolves.toEqual({ title: 'Public Notes' });
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('aborts even by-url fallback if another session replaces the cleared session mid-flight', async () => {
    currentPath = '/u/ada/notes';
    tokenStorage.save(EXPIRED);

    const call = httpClient.get<{ title: string }>('/api/notebooks/by-url/ada/notes', {
      auth: 'optional',
    });
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));

    const request = await nextRequest('/api/notebooks/by-url/ada/notes');
    tokenStorage.save(OTHER);
    request.resolve(jsonResponse({ title: 'Public Notes' }));

    await expect(call).rejects.toMatchObject({ name: 'AbortError' });
  });

  it('forwards custom headers and falls back anonymously on notebook page tree reads', async () => {
    currentPath = '/n/ada/notes';
    tokenStorage.save(EXPIRED);

    const call = httpClient.get<unknown[]>('/api/notebooks/nb-1/tree', {
      headers: { 'X-Notebook-Code': 'ABCD-1234' },
      auth: 'optional',
    });
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));

    const request = await nextRequest('/api/notebooks/nb-1/tree');
    expect(request.headers['Authorization']).toBeUndefined();
    expect(request.headers['X-Notebook-Code']).toBe('ABCD-1234');
    request.resolve(jsonResponse([]));

    await expect(call).resolves.toEqual([]);
  });

  it('returns raw text without JSON parsing or undefined for getText', async () => {
    tokenStorage.save(FRESH);

    const jsonTextCall = httpClient.getText('/api/pages/p-1/markdown');
    (await nextRequest('/api/pages/p-1/markdown')).resolve(
      new Response('{"a":1}', { status: 200, headers: { 'Content-Type': 'text/markdown' } }),
    );
    await expect(jsonTextCall).resolves.toBe('{"a":1}');

    const emptyCall = httpClient.getText('/api/pages/p-1/markdown');
    (await nextRequest('/api/pages/p-1/markdown')).resolve(
      new Response('', { status: 200, headers: { 'Content-Type': 'text/markdown' } }),
    );
    await expect(emptyCall).resolves.toBe('');

    const errorCall = httpClient.getText('/api/pages/p-1/markdown');
    (await nextRequest('/api/pages/p-1/markdown')).resolve(
      jsonResponse({ code: 'page_not_found', detail: 'Not found' }, 404),
    );
    await expect(errorCall).rejects.toMatchObject({
      status: 404,
      body: { code: 'page_not_found' },
    });
  });
});
