import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import type { AuthSessionResponse, UserProfileResponse } from '../api';
import { AuthStore } from './auth-store';
import { SessionRefresher } from './session-refresher';
import { TokenStorage } from './token-storage';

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

describe('AuthStore', () => {
  let testing: HttpTestingController;
  let tokens: TokenStorage;
  let store: AuthStore;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()],
    });
    testing = TestBed.inject(HttpTestingController);
    tokens = TestBed.inject(TokenStorage);
    store = TestBed.inject(AuthStore);
  });

  afterEach(() => testing.verify());

  it('drops the local session before the server answers', async () => {
    tokens.save(SESSION);

    const loggedOut = store.logout();

    expect(tokens.isAuthenticated()).toBe(false);

    const revoke = testing.expectOne('/api/auth/logout');
    expect(revoke.request.body).toEqual({ refreshToken: 'refresh' });
    revoke.flush(null);

    await loggedOut;
  });

  it('revokes the pair a renewal rotated instead of storing it after signing out', async () => {
    tokens.save(SESSION);
    const renewal = TestBed.inject(SessionRefresher).refresh();
    const refresh = await nextRequest(testing, '/api/auth/refresh');

    const loggedOut = store.logout();
    const revokeOld = testing.expectOne('/api/auth/logout');
    expect(revokeOld.request.body).toEqual({ refreshToken: 'refresh' });
    revokeOld.flush(null);

    // The rotation lands only after the visitor is gone, and the server already accepted it.
    refresh.flush(ROTATED);

    await expect(renewal).resolves.toBeNull();
    expect(tokens.isAuthenticated()).toBe(false);

    const revokeRotated = await nextRequest(testing, '/api/auth/logout');
    expect(revokeRotated.request.body).toEqual({ refreshToken: 'rotated' });
    revokeRotated.flush(null);

    await loggedOut;
    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('updates the profile of the session that asked for it', async () => {
    tokens.save(SESSION);
    const profile = store.refreshProfile();

    testing.expectOne('/api/auth/me').flush({ ...USER, displayName: 'Rio II' });

    await profile;
    expect(tokens.user()?.displayName).toBe('Rio II');
  });

  it('revokes the pair another tab rotated before signing out', async () => {
    tokens.save(SESSION);
    writeElsewhere(ROTATED);

    const loggedOut = store.logout();

    const revoke = testing.expectOne('/api/auth/logout');
    expect(revoke.request.body).toEqual({ refreshToken: 'rotated' });
    revoke.flush(null);

    await loggedOut;
    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('does not apply a profile fetched before another tab signed out', async () => {
    tokens.save(SESSION);
    const profile = store.refreshProfile();
    const me = testing.expectOne('/api/auth/me');

    writeElsewhere(null);
    me.flush({ ...USER, displayName: 'Rio II' });

    await profile;
    expect(tokens.isAuthenticated()).toBe(false);
    expect(tokens.user()).toBeNull();
  });

  it('does not apply a profile fetched before another tab signed in as somebody else', async () => {
    tokens.save(SESSION);
    const profile = store.refreshProfile();
    const me = testing.expectOne('/api/auth/me');

    writeElsewhere(REPLACEMENT);
    me.flush({ ...USER, displayName: 'Rio II' });

    await profile;
    expect(tokens.user()?.userName).toBe('ada');
    expect(tokens.user()?.displayName).toBe('Rio');
  });

  it('does not let a late profile response overwrite a newer session', async () => {
    tokens.save(SESSION);
    const profile = store.refreshProfile();
    const me = testing.expectOne('/api/auth/me');

    tokens.save(REPLACEMENT);
    me.flush({ ...USER, displayName: 'Rio II' });

    await profile;
    expect(tokens.user()?.userName).toBe('ada');
  });

  it('asks for nothing when there is no session to ask about', async () => {
    await store.refreshProfile();

    expect(testing.match('/api/auth/me')).toHaveLength(0);
  });
});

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

/**
 * Writes what another tab leaves behind. The payload is read back by this tab explicitly, as it
 * would be through a storage event that has not been delivered yet.
 */
function writeElsewhere(session: AuthSessionResponse | null): void {
  const raw = localStorage.getItem('sharpnote.session');
  const envelope = JSON.parse(raw ?? 'null') as Partial<Record<string, unknown>> | null;
  const revision = envelope?.['revision'];

  localStorage.setItem(
    'sharpnote.session',
    JSON.stringify({
      ...envelope,
      revision: (typeof revision === 'number' ? revision : 0) + 1,
      session,
    }),
  );
}
