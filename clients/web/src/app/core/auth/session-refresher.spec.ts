import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { AuthSessionResponse } from '../api';
import { SessionRefresher } from './session-refresher';
import { TokenStorage } from './token-storage';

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

/** The same visitor signing in again: a new session with a new pair of tokens. */
const SIGNED_IN_AGAIN: AuthSessionResponse = {
  ...SESSION,
  accessToken: 'fresh-login',
  accessTokenExpiresAtUtc: LATER,
  refreshToken: 'second',
};

describe('SessionRefresher', () => {
  let testing: HttpTestingController;
  let tokens: TokenStorage;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    testing = TestBed.inject(HttpTestingController);
    tokens = TestBed.inject(TokenStorage);
  });

  afterEach(() => testing.verify());

  it('exchanges the refresh token once for concurrent callers', async () => {
    tokens.save(SESSION);
    const refresher = TestBed.inject(SessionRefresher);

    const first = refresher.refresh();
    const second = refresher.refresh();

    (await nextRequest(testing, '/api/auth/refresh')).flush(ROTATED);

    await expect(first).resolves.toBe('renewed');
    await expect(second).resolves.toBe('renewed');
    expect(tokens.accessToken()).toBe('renewed');
    expect(tokens.refreshToken()).toBe('rotated');
  });

  it('clears the session when the server rejects the refresh token', async () => {
    tokens.save(SESSION);
    const pending = TestBed.inject(SessionRefresher).refresh();

    (await nextRequest(testing, '/api/auth/refresh')).flush(null, {
      status: 401,
      statusText: 'Unauthorized',
    });

    await expect(pending).resolves.toBeNull();
    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('keeps the session when the renewal fails for a reason that is not a rejection', async () => {
    tokens.save(SESSION);
    const pending = TestBed.inject(SessionRefresher).refresh();

    (await nextRequest(testing, '/api/auth/refresh')).flush(null, {
      status: 503,
      statusText: 'Service Unavailable',
    });

    await expect(pending).resolves.toBeNull();
    expect(tokens.isAuthenticated()).toBe(true);
    expect(tokens.accessToken()).toBe('stale');
  });

  it('keeps the session when the network drops the renewal', async () => {
    tokens.save(SESSION);
    const pending = TestBed.inject(SessionRefresher).refresh();

    (await nextRequest(testing, '/api/auth/refresh')).error(new ProgressEvent('Network error'));

    await expect(pending).resolves.toBeNull();
    expect(tokens.isAuthenticated()).toBe(true);
  });

  it('does not spend a request on a refresh token that already expired', async () => {
    tokens.save({ ...SESSION, refreshTokenExpiresAtUtc: STALE });

    await expect(TestBed.inject(SessionRefresher).refresh()).resolves.toBeNull();

    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('reports no session when there is nothing to refresh', async () => {
    await expect(TestBed.inject(SessionRefresher).refresh()).resolves.toBeNull();

    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('does not let a late renewal overwrite the session that replaced it', async () => {
    tokens.save(SESSION);
    const pending = TestBed.inject(SessionRefresher).refresh();
    const refresh = await nextRequest(testing, '/api/auth/refresh');

    tokens.save(REPLACEMENT);
    refresh.flush(ROTATED);

    // Null is what tells the caller it has no token of its own to send anything with.
    await expect(pending).resolves.toBeNull();
    expect(tokens.accessToken()).toBe('other');
    expect(tokens.refreshToken()).toBe('other-refresh');
    // The rotation the visitor will never see must not stay usable on the server.
    const revoke = await nextRequest(testing, '/api/auth/logout');
    expect(revoke.request.body).toEqual({ refreshToken: 'rotated' });
    revoke.flush(null);
  });

  it('does not let a late renewal overwrite a new sign-in by the same visitor', async () => {
    tokens.save(SESSION);
    const pending = TestBed.inject(SessionRefresher).refresh();
    const refresh = await nextRequest(testing, '/api/auth/refresh');

    tokens.save(SIGNED_IN_AGAIN);
    refresh.flush(ROTATED);

    await expect(pending).resolves.toBeNull();
    expect(tokens.accessToken()).toBe('fresh-login');
    expect(tokens.refreshToken()).toBe('second');

    const revoke = await nextRequest(testing, '/api/auth/logout');
    expect(revoke.request.body).toEqual({ refreshToken: 'rotated' });
    revoke.flush(null);
  });

  it('does not spend a request on the session that replaced the one it queued for', async () => {
    const release = withHeldLock();

    try {
      tokens.save(SESSION);
      const pending = TestBed.inject(SessionRefresher).refresh();

      // Signed in as somebody else while the renewal waited for the tab that held the lock.
      tokens.save(REPLACEMENT);
      release();

      await expect(pending).resolves.toBeNull();

      expect(testing.match('/api/auth/refresh')).toHaveLength(0);
      expect(tokens.accessToken()).toBe('other');
      expect(tokens.refreshToken()).toBe('other-refresh');
    } finally {
      restoreLocks();
    }
  });

  it('tries again after a renewal that failed without ending the session', async () => {
    tokens.save(SESSION);
    const refresher = TestBed.inject(SessionRefresher);
    const failed = refresher.refresh();

    (await nextRequest(testing, '/api/auth/refresh')).flush(null, {
      status: 503,
      statusText: 'Service Unavailable',
    });

    await expect(failed).resolves.toBeNull();

    // The failure is not remembered as this session's answer.
    const retried = refresher.refresh();
    (await nextRequest(testing, '/api/auth/refresh')).flush(ROTATED);

    await expect(retried).resolves.toBe('renewed');
    expect(tokens.refreshToken()).toBe('rotated');
  });

  it('does not sign out a session that started while the old renewal was rejected', async () => {
    tokens.save(SESSION);
    const pending = TestBed.inject(SessionRefresher).refresh();
    const refresh = await nextRequest(testing, '/api/auth/refresh');

    tokens.save(REPLACEMENT);
    refresh.flush(null, { status: 401, statusText: 'Unauthorized' });

    await expect(pending).resolves.toBeNull();
    expect(tokens.isAuthenticated()).toBe(true);
    expect(tokens.user()?.userName).toBe('ada');
  });

  it('uses the pair another tab already rotated instead of rotating again', async () => {
    tokens.save(SESSION);
    rotateElsewhere(ROTATED);

    await expect(TestBed.inject(SessionRefresher).refresh()).resolves.toBe('renewed');

    expect(testing.match('/api/auth/refresh')).toHaveLength(0);
    expect(tokens.accessToken()).toBe('renewed');
    expect(tokens.refreshToken()).toBe('rotated');
  });
});

/** Writes what another tab that rotated the current session leaves behind. */
function rotateElsewhere(session: AuthSessionResponse): void {
  const raw = localStorage.getItem('sharpnote.session');
  const envelope = JSON.parse(raw ?? 'null') as Partial<Record<string, unknown>> | null;

  localStorage.setItem(
    'sharpnote.session',
    JSON.stringify({ ...envelope, revision: revisionOf(envelope) + 1, session }),
  );
}

/**
 * Makes the tab wait for the session lock, as it does when another tab is spending the refresh
 * token: the renewal finds out that its session is gone only once the lock is granted.
 */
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

/** Puts the environment back to renewing without the Web Locks API, as the tab does by default. */
function restoreLocks(): void {
  if (previousLocks === undefined) {
    Reflect.deleteProperty(globalThis.navigator, 'locks');
  } else {
    Object.defineProperty(globalThis.navigator, 'locks', previousLocks);
  }

  previousLocks = undefined;
}

let previousLocks: PropertyDescriptor | undefined;

function revisionOf(envelope: Partial<Record<string, unknown>> | null): number {
  const revision = envelope?.['revision'];

  return typeof revision === 'number' ? revision : 0;
}

async function nextRequest(testing: HttpTestingController, url: string) {
  for (let attempt = 0; attempt < 20; attempt += 1) {
    const matches = testing.match(url);

    if (matches.length > 0) {
      return matches[0]!;
    }

    await new Promise((resolve) => setTimeout(resolve, 0));
  }

  throw new Error(`Nothing was sent to ${url}.`);
}
