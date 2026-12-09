import type { AuthSessionResponse } from '../api';
import { sessionRefresher } from './session-refresher';
import { tokenStorage } from './token-storage';

const STALE = '2020-01-01T00:00:00+00:00';
const LATER = '2099-01-01T00:00:00+00:00';

const USER = {
  id: '01930000-0000-7000-8000-000000000000',
  userName: 'rio',
  email: 'rio@example.com',
  displayName: 'Rio',
  createdAtUtc: '2026-11-22T00:00:00+00:00',
};

const SESSION: AuthSessionResponse = {
  user: USER,
  accessToken: 'stale',
  accessTokenExpiresAtUtc: STALE,
  refreshToken: 'refresh',
  refreshTokenExpiresAtUtc: LATER,
};

const ROTATED: AuthSessionResponse = {
  ...SESSION,
  accessToken: 'renewed',
  accessTokenExpiresAtUtc: LATER,
  refreshToken: 'rotated',
};

const REPLACEMENT: AuthSessionResponse = {
  ...ROTATED,
  user: { ...USER, id: '01930000-0000-7000-8000-000000000001', userName: 'ada' },
  accessToken: 'other',
  refreshToken: 'other-refresh',
};

const SIGNED_IN_AGAIN: AuthSessionResponse = {
  ...SESSION,
  accessToken: 'fresh-login',
  accessTokenExpiresAtUtc: LATER,
  refreshToken: 'second',
};

interface PendingFetch {
  url: string;
  init: RequestInit | undefined;
  body: unknown;
  resolve: (response: Response) => void;
  reject: (error: unknown) => void;
}

function jsonResponse(data: unknown, status = 200): Response {
  const body = data === null || data === undefined ? null : JSON.stringify(data);
  return new Response(body, {
    status,
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
  });
}

describe('sessionRefresher', () => {
  let pending: PendingFetch[];

  beforeEach(() => {
    localStorage.clear();
    Reflect.deleteProperty(navigator, 'locks');
    tokenStorage.resetForTest();
    sessionRefresher.resetForTest();
    pending = [];

    vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      const body = typeof init?.body === 'string' ? (JSON.parse(init.body) as unknown) : undefined;
      return new Promise<Response>((resolve, reject) => {
        pending.push({ url, init, body, resolve, reject });
      });
    });
  });

  afterEach(() => {
    vi.restoreAllMocks();
    Reflect.deleteProperty(navigator, 'locks');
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

  it('exchanges the refresh token once for concurrent callers', async () => {
    tokenStorage.save(SESSION);

    const first = sessionRefresher.refresh();
    const second = sessionRefresher.refresh();

    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(ROTATED));

    await expect(first).resolves.toBe('renewed');
    await expect(second).resolves.toBe('renewed');
    expect(tokenStorage.accessToken()).toBe('renewed');
    expect(tokenStorage.refreshToken()).toBe('rotated');
  });

  it('clears the session when the server rejects the refresh token', async () => {
    tokenStorage.save(SESSION);
    const call = sessionRefresher.refresh();

    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 401));

    await expect(call).resolves.toBeNull();
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('keeps the session when the renewal fails for a reason that is not a rejection', async () => {
    tokenStorage.save(SESSION);
    const call = sessionRefresher.refresh();

    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 503));

    await expect(call).resolves.toBeNull();
    expect(tokenStorage.isAuthenticated()).toBe(true);
    expect(tokenStorage.accessToken()).toBe('stale');
  });

  it('keeps the session when the network drops the renewal', async () => {
    tokenStorage.save(SESSION);
    const call = sessionRefresher.refresh();

    (await nextRequest('/api/auth/refresh')).reject(new TypeError('Network error'));

    await expect(call).resolves.toBeNull();
    expect(tokenStorage.isAuthenticated()).toBe(true);
  });

  it('does not spend a request on a refresh token that already expired', async () => {
    tokenStorage.save({ ...SESSION, refreshTokenExpiresAtUtc: STALE });

    await expect(sessionRefresher.refresh()).resolves.toBeNull();
    expect(tokenStorage.isAuthenticated()).toBe(false);
    expect(pending).toHaveLength(0);
  });

  it('reports no session when there is nothing to refresh', async () => {
    await expect(sessionRefresher.refresh()).resolves.toBeNull();
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('does not let a late renewal overwrite the session that replaced it', async () => {
    tokenStorage.save(SESSION);
    const call = sessionRefresher.refresh();
    const refresh = await nextRequest('/api/auth/refresh');

    tokenStorage.save(REPLACEMENT);
    refresh.resolve(jsonResponse(ROTATED));

    await expect(call).resolves.toBeNull();
    expect(tokenStorage.accessToken()).toBe('other');
    expect(tokenStorage.refreshToken()).toBe('other-refresh');

    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: 'rotated' });
    revoke.resolve(jsonResponse(null, 204));
  });

  it('does not let a late renewal overwrite a new sign-in by the same visitor', async () => {
    tokenStorage.save(SESSION);
    const call = sessionRefresher.refresh();
    const refresh = await nextRequest('/api/auth/refresh');

    tokenStorage.save(SIGNED_IN_AGAIN);
    refresh.resolve(jsonResponse(ROTATED));

    await expect(call).resolves.toBeNull();
    expect(tokenStorage.accessToken()).toBe('fresh-login');
    expect(tokenStorage.refreshToken()).toBe('second');

    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: 'rotated' });
    revoke.resolve(jsonResponse(null, 204));
  });

  it('does not spend a request on the session that replaced the one it queued for', async () => {
    const release = withHeldLock();

    try {
      tokenStorage.save(SESSION);
      const call = sessionRefresher.refresh();

      tokenStorage.save(REPLACEMENT);
      release();

      await expect(call).resolves.toBeNull();
      expect(pending.filter((item) => item.url === '/api/auth/refresh')).toHaveLength(0);
      expect(tokenStorage.accessToken()).toBe('other');
      expect(tokenStorage.refreshToken()).toBe('other-refresh');
    } finally {
      restoreLocks();
    }
  });

  it('tries again after a renewal that failed without ending the session', async () => {
    tokenStorage.save(SESSION);
    const failed = sessionRefresher.refresh();

    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(null, 503));
    await expect(failed).resolves.toBeNull();

    const retried = sessionRefresher.refresh();
    (await nextRequest('/api/auth/refresh')).resolve(jsonResponse(ROTATED));

    await expect(retried).resolves.toBe('renewed');
    expect(tokenStorage.refreshToken()).toBe('rotated');
  });

  it('does not sign out a session that started while the old renewal was rejected', async () => {
    tokenStorage.save(SESSION);
    const call = sessionRefresher.refresh();
    const refresh = await nextRequest('/api/auth/refresh');

    tokenStorage.save(REPLACEMENT);
    refresh.resolve(jsonResponse(null, 401));

    await expect(call).resolves.toBeNull();
    expect(tokenStorage.isAuthenticated()).toBe(true);
    expect(tokenStorage.user()?.userName).toBe('ada');
  });

  it('uses the refresh token another tab rotated when refreshing', async () => {
    tokenStorage.save(SESSION);
    rotateElsewhere(ROTATED);

    const call = sessionRefresher.refresh();
    const request = await nextRequest('/api/auth/refresh');
    expect(request.body).toEqual({ refreshToken: 'rotated' });

    const next = { ...ROTATED, accessToken: 'renewed-2', refreshToken: 'rotated-2' };
    request.resolve(jsonResponse(next));

    await expect(call).resolves.toBe('renewed-2');
    expect(tokenStorage.accessToken()).toBe('renewed-2');
    expect(tokenStorage.refreshToken()).toBe('rotated-2');
  });
});

function rotateElsewhere(session: AuthSessionResponse): void {
  const raw = localStorage.getItem('sharpnote.session');
  const envelope = JSON.parse(raw ?? 'null') as Partial<Record<string, unknown>> | null;

  localStorage.setItem(
    'sharpnote.session',
    JSON.stringify({
      ...envelope,
      revision: revisionOf(envelope) + 1,
      refresh: {
        refreshToken: session.refreshToken,
        refreshTokenExpiresAtUtc: session.refreshTokenExpiresAtUtc,
      },
    }),
  );
}

let previousLocks: PropertyDescriptor | undefined;

function withHeldLock(): () => void {
  let release: () => void = () => undefined;
  const granted = new Promise<void>((resolve) => {
    release = resolve;
  });

  const manager = {
    request: async <T>(_name: string, action: () => Promise<T>): Promise<T> => {
      await granted;
      return action();
    },
  };

  previousLocks = Object.getOwnPropertyDescriptor(globalThis.navigator, 'locks');

  Object.defineProperty(globalThis.navigator, 'locks', {
    value: manager,
    configurable: true,
  });

  return release;
}

function restoreLocks(): void {
  if (previousLocks === undefined) {
    Reflect.deleteProperty(globalThis.navigator, 'locks');
  } else {
    Object.defineProperty(globalThis.navigator, 'locks', previousLocks);
  }

  previousLocks = undefined;
}

function revisionOf(envelope: Partial<Record<string, unknown>> | null): number {
  const revision = envelope?.['revision'];

  return typeof revision === 'number' ? revision : 0;
}
