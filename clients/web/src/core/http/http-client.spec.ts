import type { AuthSessionResponse, UserProfileResponse } from '../api';
import { sessionManager } from '../auth/session-manager';
import { SESSION_STORAGE_KEY } from '../auth/session-storage';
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
  sessionId: 'sess-1',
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

function jsonResponse(data: unknown, status = 200): Response {
  const body = data === null || data === undefined ? null : JSON.stringify(data);
  return new Response(body, {
    status,
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
  });
}

interface PendingFetch {
  url: string;
  headers: Record<string, string>;
  body: unknown;
  resolve: (response: Response) => void;
}

describe('httpClient', () => {
  let pending: PendingFetch[];
  let expiredRedirects: string[];
  let currentPath: string;

  beforeEach(() => {
    localStorage.clear();
    sessionManager.resetForTest();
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

  async function seedSession(session: AuthSessionResponse): Promise<void> {
    const login = sessionManager.login({ identifier: 'rio', password: 'pw' });
    (await nextRequest('/api/auth/login')).resolve(jsonResponse(session));
    await login;
  }

  it('attaches the access token to api requests only', async () => {
    await seedSession(FRESH);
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

  it('stops using a live access token when storage is blocked, but still fetches public notes', async () => {
    await seedSession(FRESH);
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('Denied', 'SecurityError');
    });
    await expect(httpClient.get('/api/auth/me')).rejects.toMatchObject({ name: 'AbortError' });
    expect(pending).toHaveLength(0);
    const call = httpClient.get('/api/notebooks/by-url/ada/notes', { auth: 'optional' });
    const request = await nextRequest('/api/notebooks/by-url/ada/notes');
    expect(request.headers['Authorization']).toBeUndefined();
    request.resolve(jsonResponse({ title: 'Public Notes' }));
    await expect(call).resolves.toEqual({ title: 'Public Notes' });
    expect(expiredRedirects).toEqual([]);
  });

  it('renews an expired access token before sending', async () => {
    await seedSession(EXPIRED);
    const call = httpClient.get('/api/auth/me');

    (await nextRequest('/api/auth/refresh')).resolve(
      jsonResponse({ ...FRESH, accessToken: 'renewed', refreshToken: 'refresh-2' }),
    );

    const request = await nextRequest('/api/auth/me');
    expect(request.headers['Authorization']).toBe('Bearer renewed');
    request.resolve(jsonResponse(USER));

    await expect(call).resolves.toEqual(USER);
  });

  it('refreshes once and replays GET on 401 token_expired', async () => {
    await seedSession(FRESH);
    const call = httpClient.get('/api/auth/me');

    (await nextRequest('/api/auth/me')).resolve(jsonResponse({ code: 'token_expired' }, 401));
    (await nextRequest('/api/auth/refresh')).resolve(
      jsonResponse({ ...FRESH, accessToken: 'renewed', refreshToken: 'refresh-2' }),
    );

    const replay = await nextRequest('/api/auth/me');
    expect(replay.headers['Authorization']).toBe('Bearer renewed');
    replay.resolve(jsonResponse(USER));

    await expect(call).resolves.toEqual(USER);
  });

  it('discards a late profile response after switching accounts', async () => {
    await seedSession(FRESH);
    const profile = httpClient.get('/api/auth/me');
    const request = await nextRequest('/api/auth/me');
    await seedSession({ ...FRESH, sessionId: 'new-session', user: { ...USER, id: 'other' } });
    request.resolve(jsonResponse(USER));
    await expect(profile).rejects.toMatchObject({ name: 'AbortError' });
    expect(sessionManager.currentSessionId()).toBe('new-session');
  });

  it('does not refresh on 403 or non-token_expired 401', async () => {
    await seedSession(FRESH);

    const forbiddenCall = httpClient.get('/api/auth/me');
    (await nextRequest('/api/auth/me')).resolve(jsonResponse({ code: 'forbidden' }, 403));
    await expect(forbiddenCall).rejects.toMatchObject({ status: 403 });

    const invalidCall = httpClient.get('/api/auth/me');
    (await nextRequest('/api/auth/me')).resolve(jsonResponse({ code: 'invalid_token' }, 401));
    await expect(invalidCall).rejects.toMatchObject({ status: 401 });

    expect(pending.filter((item) => item.url === '/api/auth/refresh')).toHaveLength(0);
  });

  it('redirects to login on protected page when refresh returns 401 invalid_refresh_token', async () => {
    currentPath = '/notes';
    await seedSession(FRESH);

    const call = httpClient.get('/api/auth/me');
    (await nextRequest('/api/auth/me')).resolve(jsonResponse({ code: 'token_expired' }, 401));
    (await nextRequest('/api/auth/refresh')).resolve(
      jsonResponse({ code: 'invalid_refresh_token' }, 401),
    );

    await expect(call).rejects.toBeTruthy();
    expect(expiredRedirects).toEqual(['/notes']);
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
  });

  it('does not sign out on transient 503 during refresh', async () => {
    currentPath = '/notes';
    await seedSession(FRESH);

    const call = httpClient.get('/api/auth/me');
    (await nextRequest('/api/auth/me')).resolve(jsonResponse({ code: 'token_expired' }, 401));
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 503));

    await expect(call).rejects.toBeTruthy();
    expect(expiredRedirects).toEqual([]);
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).not.toBeNull();
  });

  it('falls back to anonymous GET on auth optional when reload renewal hits 401', async () => {
    localStorage.setItem(
      SESSION_STORAGE_KEY,
      JSON.stringify({
        sessionId: 'sess-1',
        refreshToken: 'refresh',
        refreshTokenExpiresAtUtc: LATER,
      }),
    );
    sessionManager.resetForTest();

    const call = httpClient.get<{ title: string }>('/api/notebooks/by-url/ada/notes', {
      auth: 'optional',
    });
    (await nextRequest('/api/auth/refresh')).resolve(
      jsonResponse({ code: 'invalid_refresh_token' }, 401),
    );

    const request = await nextRequest('/api/notebooks/by-url/ada/notes');
    expect(request.headers['Authorization']).toBeUndefined();
    request.resolve(jsonResponse({ title: 'Public Notes' }));

    await expect(call).resolves.toEqual({ title: 'Public Notes' });
  });
});
