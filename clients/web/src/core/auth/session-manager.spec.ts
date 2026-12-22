import type { AuthSessionResponse, UserProfileResponse } from '../api';
import * as drafts from '../drafts/draft-storage';
import { useAuthStore } from './auth-store';
import { sessionManager } from './session-manager';
import { SESSION_STORAGE_KEY, sessionStorage } from './session-storage';

const STALE = '2020-01-01T00:00:00+00:00';
const LATER = '2099-01-01T00:00:00+00:00';

const USER: UserProfileResponse = {
  id: '01930000-0000-7000-8000-000000000000',
  userName: 'rio',
  email: 'rio@example.com',
  displayName: 'Rio',
  createdAtUtc: '2026-11-22T00:00:00+00:00',
};

const SESSION: AuthSessionResponse = {
  user: USER,
  sessionId: 'sess-1',
  accessToken: 'stale',
  accessTokenExpiresAtUtc: STALE,
  refreshToken: 'refresh-1',
  refreshTokenExpiresAtUtc: LATER,
};

const ROTATED: AuthSessionResponse = {
  ...SESSION,
  accessToken: 'renewed',
  accessTokenExpiresAtUtc: LATER,
  refreshToken: 'refresh-2',
};

const REPLACEMENT: AuthSessionResponse = {
  ...ROTATED,
  sessionId: 'sess-2',
  user: { ...USER, id: '01930000-0000-7000-8000-000000000001', userName: 'ada' },
  accessToken: 'other',
  refreshToken: 'other-refresh',
};

function saveRecord({ sessionId, refreshToken, refreshTokenExpiresAtUtc }: AuthSessionResponse) {
  localStorage.setItem(
    SESSION_STORAGE_KEY,
    JSON.stringify({ sessionId, refreshToken, refreshTokenExpiresAtUtc }),
  );
}

function removeFakeWebLocks(): void {
  Object.defineProperty(globalThis.navigator, 'locks', {
    configurable: true,
    value: undefined,
  });
}

function jsonResponse(data: unknown, status = 200): Response {
  const body = data === null || data === undefined ? null : JSON.stringify(data);
  return new Response(body, {
    status,
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
  });
}

interface PendingFetch {
  url: string;
  body: unknown;
  resolve: (response: Response) => void;
}

describe('sessionManager', () => {
  let pending: PendingFetch[];

  beforeEach(() => {
    localStorage.clear();
    sessionManager.resetForTest();
    pending = [];

    vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as unknown) : undefined;
      return new Promise<Response>((resolve) => {
        pending.push({ url, body, resolve });
      });
    });
  });

  afterEach(() => {
    vi.restoreAllMocks();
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

  it('persists only sessionId, refreshToken, and refreshTokenExpiresAtUtc on login', async () => {
    const attempt = sessionManager.login({ identifier: 'rio', password: 'password' });
    (await nextRequest('/api/auth/login')).resolve(jsonResponse(ROTATED));
    await expect(attempt).resolves.toBe(true);

    const saved = JSON.parse(localStorage.getItem(SESSION_STORAGE_KEY) ?? 'null') as Record<
      string,
      unknown
    >;
    expect(saved).toEqual({
      sessionId: 'sess-1',
      refreshToken: 'refresh-2',
      refreshTokenExpiresAtUtc: LATER,
    });
    expect(saved).not.toHaveProperty('accessToken');
    expect(useAuthStore.getState().status).toBe('authenticated');
    expect(useAuthStore.getState().sessionId).toBe('sess-1');
  });

  it('blocks login and registration without Web Locks and leaves saved records alone', async () => {
    saveRecord(SESSION);
    removeFakeWebLocks();
    sessionManager.resetForTest();
    await sessionManager.restore();
    expect(useAuthStore.getState().status).toBe('unavailable');
    await expect(sessionManager.login({ identifier: 'rio', password: 'password' })).resolves.toBe(
      false,
    );
    await expect(
      sessionManager.register({
        userName: 'rio',
        displayName: 'Rio',
        email: USER.email,
        password: 'password',
      }),
    ).resolves.toBe(false);
    expect(pending).toHaveLength(0);
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toContain(SESSION.refreshToken);
  });

  it('does not submit registration when the browser denies the lock', async () => {
    vi.spyOn(navigator.locks, 'request').mockRejectedValue(
      new DOMException('Denied', 'SecurityError'),
    );
    await expect(
      sessionManager.register({
        userName: 'rio',
        displayName: 'Rio',
        email: USER.email,
        password: 'password',
      }),
    ).resolves.toBe(false);
    expect(useAuthStore.getState().status).toBe('unavailable');
    expect(pending).toHaveLength(0);
  });

  it('does not submit login if storage is read-only', async () => {
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new DOMException('Denied', 'SecurityError');
    });
    await expect(sessionManager.login({ identifier: 'rio', password: 'password' })).resolves.toBe(
      false,
    );
    expect(useAuthStore.getState().status).toBe('unavailable');
    expect(pending).toHaveLength(0);
  });

  it('does not keep a memory-only session if saving a new sign-in fails', async () => {
    const login = sessionManager.login({ identifier: 'rio', password: 'password' });
    const request = await nextRequest('/api/auth/login');
    vi.spyOn(sessionStorage, 'replace').mockReturnValue(false);
    request.resolve(jsonResponse(ROTATED));
    await expect(login).resolves.toBe(false);
    expect(useAuthStore.getState().status).toBe('unavailable');
    expect(useAuthStore.getState().user).toBeNull();
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: ROTATED.refreshToken });
    revoke.resolve(jsonResponse(null, 204));
  });

  it('pauses sign-in on lost storage access and restores the latest record on retry', async () => {
    const login = sessionManager.login({ identifier: 'rio', password: 'password' });
    (await nextRequest('/api/auth/login')).resolve(jsonResponse(ROTATED));
    await login;
    const read = vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('Denied', 'SecurityError');
    });
    window.dispatchEvent(new StorageEvent('storage', { key: SESSION_STORAGE_KEY }));
    expect(useAuthStore.getState().status).toBe('unavailable');
    expect(useAuthStore.getState().user).toBeNull();
    expect(pending).toHaveLength(0);
    read.mockRestore();
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toContain(ROTATED.refreshToken);
    saveRecord(REPLACEMENT);
    const retry = sessionManager.restore();
    const refresh = await nextRequest('/api/auth/refresh');
    expect(refresh.body).toEqual({ refreshToken: REPLACEMENT.refreshToken });
    refresh.resolve(jsonResponse(REPLACEMENT));
    await retry;
    expect(useAuthStore.getState().user).toEqual(REPLACEMENT.user);
  });

  it('discards a late login if another tab signed in first', async () => {
    const attempt = sessionManager.login({ identifier: 'rio', password: 'password' });
    const req = await nextRequest('/api/auth/login');

    saveRecord(REPLACEMENT);
    req.resolve(jsonResponse(SESSION));

    await expect(attempt).resolves.toBe(false);
    expect(sessionManager.currentSessionId()).toBe('sess-2');
    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: SESSION.refreshToken });
    revoke.resolve(jsonResponse(null, 204));
    const restored = sessionManager.restore();
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(REPLACEMENT));
    await restored;
  });

  it('keeps this tab access token when another tab rotates the same sessionId', async () => {
    const login = sessionManager.login({ identifier: 'rio', password: 'password' });
    (await nextRequest('/api/auth/login')).resolve(jsonResponse(ROTATED));
    await login;

    localStorage.setItem(
      SESSION_STORAGE_KEY,
      JSON.stringify({
        sessionId: ROTATED.sessionId,
        refreshToken: 'refresh-3',
        refreshTokenExpiresAtUtc: LATER,
      }),
    );
    sessionManager.reconcileFromStorage();

    expect(sessionManager.accessTokenNeedsRefresh()).toBe(false);
    expect(useAuthStore.getState().status).toBe('authenticated');
    expect(pending.filter((r) => r.url === '/api/auth/refresh')).toHaveLength(0);
  });

  it('does not apply a login that finishes after an intervening sign-in and logout', async () => {
    const login = sessionManager.login({ identifier: 'rio', password: 'password' });
    const late = await nextRequest('/api/auth/login');
    saveRecord(REPLACEMENT);
    sessionManager.reconcileFromStorage();
    const restore = sessionManager.restore();
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(REPLACEMENT));
    await restore;
    localStorage.removeItem(SESSION_STORAGE_KEY);
    sessionManager.reconcileFromStorage();
    late.resolve(jsonResponse(SESSION));

    await expect(login).resolves.toBe(false);
    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: SESSION.refreshToken });
    revoke.resolve(jsonResponse(null, 204));
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    expect(useAuthStore.getState().status).toBe('anonymous');
  });

  it('restores the replacement detected inside the lock even before the storage event', async () => {
    saveRecord(SESSION);
    sessionManager.resetForTest();
    const waiting = sessionManager.refresh();
    saveRecord(REPLACEMENT);
    await expect(waiting).resolves.toBeNull();
    const next = await nextRequest('/api/auth/refresh');
    expect(next.body).toEqual({ refreshToken: REPLACEMENT.refreshToken });
    sessionManager.reconcileFromStorage();
    const restore = sessionManager.restore();
    next.resolve(jsonResponse(REPLACEMENT));
    await restore;
    expect(useAuthStore.getState().user).toEqual(REPLACEMENT.user);
    expect(pending).toHaveLength(0);
  });

  it('reads the rotation committed by the previous lock holder and deduplicates callers', async () => {
    saveRecord(SESSION);
    sessionManager.resetForTest();
    const otherTab = navigator.locks.request(SESSION_STORAGE_KEY, () => saveRecord(ROTATED));
    const first = sessionManager.refresh();
    const second = sessionManager.refresh();
    await otherTab;
    const refresh = await nextRequest('/api/auth/refresh');
    expect(refresh.body).toEqual({ refreshToken: ROTATED.refreshToken });
    refresh.resolve(jsonResponse({ ...ROTATED, refreshToken: 'refresh-3' }));
    await expect(Promise.all([first, second])).resolves.toEqual(['renewed', 'renewed']);
    expect(pending).toHaveLength(0);
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toContain('refresh-3');
  });

  it('does not discard a saved session for an unclassified 401', async () => {
    saveRecord(SESSION);
    sessionManager.resetForTest();
    const restore = sessionManager.restore();
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));
    await restore;
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).not.toBeNull();
    expect(useAuthStore.getState().status).toBe('initializing');
    expect(useAuthStore.getState().error).not.toBeNull();
  });

  it('only cleans up malformed storage after re-reading under the lock', async () => {
    localStorage.setItem(SESSION_STORAGE_KEY, 'malformed');
    sessionManager.resetForTest();
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBe('malformed');
    const restore = sessionManager.restore();
    saveRecord(REPLACEMENT);
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(REPLACEMENT));
    await restore;
    expect(useAuthStore.getState().user).toEqual(REPLACEMENT.user);
  });

  it('removes an expired record during restore, never during initial hydration', async () => {
    saveRecord({ ...SESSION, refreshTokenExpiresAtUtc: STALE });
    sessionManager.resetForTest();
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).not.toBeNull();
    await sessionManager.restore();
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    expect(useAuthStore.getState().status).toBe('anonymous');
    expect(pending).toHaveLength(0);
  });

  it('discards a rotated session when writing its replacement fails', async () => {
    saveRecord(SESSION);
    sessionManager.resetForTest();
    vi.spyOn(sessionStorage, 'replace').mockReturnValueOnce(false);
    const restore = sessionManager.restore();
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(ROTATED));
    await restore;
    expect(useAuthStore.getState().status).toBe('unavailable');
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: ROTATED.refreshToken });
    revoke.resolve(jsonResponse(null, 204));
  });

  it('retains the stored record on transient refresh failure instead of signing out', async () => {
    saveRecord(SESSION);
    sessionManager.resetForTest();

    const refresh = sessionManager.refresh();
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 503));
    await expect(refresh).resolves.toBeNull();

    expect(localStorage.getItem(SESSION_STORAGE_KEY)).not.toBeNull();
    expect(useAuthStore.getState().status).toBe('initializing');
    expect(useAuthStore.getState().error).not.toBeNull();
  });

  it('clears the matching record on confirmed 401 invalid_refresh_token', async () => {
    saveRecord(SESSION);
    sessionManager.resetForTest();

    const refresh = sessionManager.refresh();
    (await nextRequest('/api/auth/refresh')).resolve(
      jsonResponse({ code: 'invalid_refresh_token' }, 401),
    );
    await expect(refresh).resolves.toBeNull();

    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    expect(useAuthStore.getState().status).toBe('anonymous');
  });

  it('does not clear the session when server logout fails', async () => {
    const login = sessionManager.login({ identifier: 'rio', password: 'password' });
    (await nextRequest('/api/auth/login')).resolve(jsonResponse(ROTATED));
    await login;

    const logout = sessionManager.logout();
    (await nextRequest('/api/auth/logout')).resolve(jsonResponse(null, 503));

    await expect(logout).rejects.toBeTruthy();
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).not.toBeNull();
    expect(useAuthStore.getState().status).toBe('authenticated');
  });

  it('clears storage and drafts only after server logout succeeds', async () => {
    const login = sessionManager.login({ identifier: 'rio', password: 'password' });
    (await nextRequest('/api/auth/login')).resolve(jsonResponse(ROTATED));
    await login;

    const clear = vi.spyOn(drafts, 'clearUserDrafts').mockResolvedValue();
    const logout = sessionManager.logout();
    (await nextRequest('/api/auth/logout')).resolve(jsonResponse(null, 204));
    await logout;

    expect(clear).toHaveBeenCalledWith(USER.id);
    expect(localStorage.getItem(SESSION_STORAGE_KEY)).toBeNull();
    expect(useAuthStore.getState().status).toBe('anonymous');
  });
});
