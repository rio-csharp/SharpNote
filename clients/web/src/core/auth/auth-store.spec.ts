import type { AuthSessionResponse, UserProfileResponse } from '../api';
import * as drafts from '../drafts/draft-storage';
import { authStore } from './auth-store';
import { sessionRefresher } from './session-refresher';
import { tokenStorage } from './token-storage';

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

interface PendingFetch {
  url: string;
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

describe('authStore', () => {
  let pending: PendingFetch[];

  beforeEach(() => {
    localStorage.clear();
    tokenStorage.resetForTest();
    sessionRefresher.resetForTest();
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

  it.each(['login', 'register'] as const)(
    'discards a late %s after another tab signs in',
    async (action) => {
      const attempt =
        action === 'login'
          ? authStore.login({ identifier: 'rio', password: 'password' })
          : authStore.register({
              email: USER.email,
              userName: USER.userName,
              displayName: USER.displayName,
              password: 'password',
            });
      const request = await nextRequest(`/api/auth/${action}`);

      writeElsewhere(REPLACEMENT);
      request.resolve(jsonResponse(SESSION));

      await expect(attempt).resolves.toBe(false);
      expect(tokenStorage.refreshToken()).toBe(REPLACEMENT.refreshToken);
      const revoke = await nextRequest('/api/auth/logout');
      expect(revoke.body).toEqual({ refreshToken: SESSION.refreshToken });
      revoke.resolve(jsonResponse(null, 204));
    },
  );

  it('drops the local session before the server answers', async () => {
    tokenStorage.save(SESSION);

    const clear = vi.spyOn(drafts, 'clearUserDrafts').mockResolvedValue();
    const loggedOut = authStore.logout();
    expect(clear).toHaveBeenCalledWith(USER.id);
    clear.mockRestore();

    expect(tokenStorage.isAuthenticated()).toBe(false);

    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: 'refresh' });
    revoke.resolve(jsonResponse(null, 204));

    await loggedOut;
  });

  it('revokes the pair a renewal rotated instead of storing it after signing out', async () => {
    tokenStorage.save(SESSION);
    const renewal = sessionRefresher.refresh();
    const refresh = await nextRequest('/api/auth/refresh');

    const loggedOut = authStore.logout();
    const revokeOld = await nextRequest('/api/auth/logout');
    expect(revokeOld.body).toEqual({ refreshToken: 'refresh' });
    revokeOld.resolve(jsonResponse(null, 204));

    refresh.resolve(jsonResponse(ROTATED));

    await expect(renewal).resolves.toBeNull();
    expect(tokenStorage.isAuthenticated()).toBe(false);

    const revokeRotated = await nextRequest('/api/auth/logout');
    expect(revokeRotated.body).toEqual({ refreshToken: 'rotated' });
    revokeRotated.resolve(jsonResponse(null, 204));

    await loggedOut;
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('updates the profile of the session that asked for it', async () => {
    tokenStorage.save({ ...SESSION, accessTokenExpiresAtUtc: LATER });
    const profile = authStore.refreshProfile();

    (await nextRequest('/api/auth/me')).resolve(jsonResponse({ ...USER, displayName: 'Rio II' }));

    await profile;
    expect(tokenStorage.user()?.displayName).toBe('Rio II');
  });

  it('revokes the pair another tab rotated before signing out', async () => {
    tokenStorage.save(SESSION);
    writeElsewhere(ROTATED);

    const loggedOut = authStore.logout();

    const revoke = await nextRequest('/api/auth/logout');
    expect(revoke.body).toEqual({ refreshToken: 'rotated' });
    revoke.resolve(jsonResponse(null, 204));

    await loggedOut;
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('does not apply a profile fetched before another tab signed out', async () => {
    tokenStorage.save({ ...SESSION, accessTokenExpiresAtUtc: LATER });
    const profile = authStore.refreshProfile();
    const me = await nextRequest('/api/auth/me');

    writeElsewhere(null);
    me.resolve(jsonResponse({ ...USER, displayName: 'Rio II' }));

    await profile;
    expect(tokenStorage.isAuthenticated()).toBe(false);
    expect(tokenStorage.user()).toBeNull();
  });

  it('does not apply a profile fetched before another tab signed in as somebody else', async () => {
    tokenStorage.save({ ...SESSION, accessTokenExpiresAtUtc: LATER });
    const profile = authStore.refreshProfile();
    const me = await nextRequest('/api/auth/me');

    writeElsewhere(REPLACEMENT);
    me.resolve(jsonResponse({ ...USER, displayName: 'Rio II' }));

    await profile;
    expect(tokenStorage.refreshToken()).toBe('other-refresh');
    expect(tokenStorage.user()).toBeNull();
  });

  it('does not let a late profile response overwrite a newer session', async () => {
    tokenStorage.save({ ...SESSION, accessTokenExpiresAtUtc: LATER });
    const profile = authStore.refreshProfile();
    const me = await nextRequest('/api/auth/me');

    tokenStorage.save(REPLACEMENT);
    me.resolve(jsonResponse({ ...USER, displayName: 'Rio II' }));

    await profile;
    expect(tokenStorage.user()?.userName).toBe('ada');
  });

  it('asks for nothing when there is no session to ask about', async () => {
    await authStore.refreshProfile();

    expect(pending.filter((item) => item.url === '/api/auth/me')).toHaveLength(0);
  });
});

function writeElsewhere(session: AuthSessionResponse | null): void {
  const raw = localStorage.getItem('sharpnote.session');
  const envelope = JSON.parse(raw ?? 'null') as Partial<Record<string, unknown>> | null;
  const revision = envelope?.['revision'];
  const currentRefresh = envelope?.['refresh'] as { refreshToken?: string } | null | undefined;
  const existingSessionId =
    typeof envelope?.['sessionId'] === 'string' ? envelope['sessionId'] : 'other-tab-session';
  const sessionId =
    session === null
      ? null
      : currentRefresh?.refreshToken === 'refresh' && session.user.id === USER.id
        ? existingSessionId
        : `tab-${session.user.id}`;

  localStorage.setItem(
    'sharpnote.session',
    JSON.stringify({
      version: 3,
      revision: (typeof revision === 'number' ? revision : 0) + 1,
      sessionId,
      refresh:
        session === null
          ? null
          : {
              refreshToken: session.refreshToken,
              refreshTokenExpiresAtUtc: session.refreshTokenExpiresAtUtc,
            },
    }),
  );
}
