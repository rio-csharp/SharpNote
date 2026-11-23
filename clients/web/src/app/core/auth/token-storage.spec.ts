import { TestBed } from '@angular/core/testing';
import type { AuthSessionResponse, UserProfileResponse } from '../api';
import { TokenStorage } from './token-storage';

const STORAGE_KEY = 'sharpnote.session';
const STALE = '2020-01-01T00:00:00+00:00';
const SOON = '2099-11-22T00:15:00+00:00';
const LATER = '2099-11-22T00:30:00+00:00';
const REFRESH_LATER = '2099-12-22T00:00:00+00:00';

const USER: UserProfileResponse = {
  id: '01930000-0000-7000-8000-000000000000',
  userName: 'rio',
  email: 'rio@example.com',
  displayName: 'Rio',
  createdAtUtc: '2026-11-22T00:00:00+00:00',
};

const OTHER_USER: UserProfileResponse = {
  ...USER,
  id: '01930000-0000-7000-8000-000000000001',
  userName: 'ada',
  email: 'ada@example.com',
  displayName: 'Ada',
};

const SESSION: AuthSessionResponse = {
  user: USER,
  accessToken: 'access',
  accessTokenExpiresAtUtc: SOON,
  refreshToken: 'refresh',
  refreshTokenExpiresAtUtc: REFRESH_LATER,
};

const RENEWED: AuthSessionResponse = {
  ...SESSION,
  accessToken: 'renewed',
  accessTokenExpiresAtUtc: LATER,
  refreshToken: 'refresh-2',
};

/** Mirrors the payload the service writes; the tests play the part of the other tab. */
interface Stored {
  version: number;
  revision: number;
  sessionId: string | null;
  session: AuthSessionResponse | null;
}

function stored(): Stored {
  const raw = localStorage.getItem(STORAGE_KEY);

  if (raw === null) {
    throw new Error('nothing is stored, so no other tab could have written it.');
  }

  return JSON.parse(raw) as Stored;
}

function writeStored(next: Stored): void {
  const raw = JSON.stringify(next);

  localStorage.setItem(STORAGE_KEY, raw);
  window.dispatchEvent(
    new StorageEvent('storage', { key: STORAGE_KEY, newValue: raw, storageArea: localStorage }),
  );
}

/** Writes what another tab wrote before its event reached this one. */
function stageStored(changes: Partial<Stored>): void {
  localStorage.setItem(STORAGE_KEY, JSON.stringify({ ...stored(), ...changes }));
}

/** Commits what another tab would commit: the same payload, one revision further along. */
function otherTab(changes: Partial<Stored>): void {
  writeStored({ ...stored(), revision: stored().revision + 1, ...changes });
}

describe('TokenStorage', () => {
  beforeEach(() => {
    localStorage.clear();
    Reflect.deleteProperty(navigator, 'locks');
    TestBed.configureTestingModule({});
  });

  afterEach(() => {
    vi.restoreAllMocks();
    Reflect.deleteProperty(navigator, 'locks');
    TestBed.resetTestingModule();
  });

  it('persists and restores the session', () => {
    TestBed.inject(TokenStorage).save(SESSION);

    expect(localStorage.getItem(STORAGE_KEY)).toContain('"accessToken":"access"');
    expect(stored().sessionId).not.toBeNull();

    TestBed.resetTestingModule();
    TestBed.configureTestingModule({});

    const restored = TestBed.inject(TokenStorage);

    expect(restored.user()?.userName).toBe('rio');
    expect(restored.isAuthenticated()).toBe(true);
    expect(restored.accessToken()).toBe('access');
  });

  it('restores a payload without rewriting it', () => {
    localStorage.setItem(
      STORAGE_KEY,
      JSON.stringify({ version: 2, revision: 7, sessionId: 'session-a', session: SESSION }),
    );
    const untouched = localStorage.getItem(STORAGE_KEY);

    const tokens = TestBed.inject(TokenStorage);

    expect(tokens.isAuthenticated()).toBe(true);
    expect(localStorage.getItem(STORAGE_KEY)).toBe(untouched);
  });

  it('restores a payload written before sessions were identified', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(SESSION));

    const tokens = TestBed.inject(TokenStorage);

    expect(tokens.user()?.userName).toBe('rio');
    expect(tokens.saveRefresh(RENEWED)).toEqual(RENEWED);
    expect(stored().version).toBe(2);
    expect(typeof stored().sessionId).toBe('string');
    expect(stored().session?.refreshToken).toBe('refresh-2');
  });

  it('forgets the tokens on clear', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    tokens.clear();

    expect(tokens.isAuthenticated()).toBe(false);
    expect(localStorage.getItem(STORAGE_KEY)).not.toContain('access');
    expect(stored().session).toBeNull();
  });

  it('treats a half-written payload as signed out', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ accessToken: 'access' }));

    const tokens = TestBed.inject(TokenStorage);

    expect(tokens.isAuthenticated()).toBe(false);
    expect(tokens.user()).toBeNull();
    expect(tokens.accessToken()).toBeNull();
  });

  it('treats unparsable storage as signed out', () => {
    localStorage.setItem(STORAGE_KEY, 'not json');

    expect(TestBed.inject(TokenStorage).isAuthenticated()).toBe(false);
  });

  it('treats a session whose refresh token expired as signed out, for every tab', () => {
    localStorage.setItem(
      STORAGE_KEY,
      JSON.stringify({ ...SESSION, refreshTokenExpiresAtUtc: '2020-01-01T00:00:00+00:00' }),
    );

    expect(TestBed.inject(TokenStorage).isAuthenticated()).toBe(false);
    expect(stored().session).toBeNull();
  });

  it('knows when the access token is worth renewing', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save({ ...SESSION, accessTokenExpiresAtUtc: STALE });
    expect(tokens.accessTokenNeedsRefresh()).toBe(true);

    tokens.save(SESSION);
    expect(tokens.accessTokenNeedsRefresh()).toBe(false);
    expect(tokens.refreshTokenExpired()).toBe(false);
  });

  it('keeps the session identity across a renewal and across a profile update', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    const generation = tokens.sessionGeneration();
    const identity = stored().sessionId;

    tokens.saveRefresh(RENEWED);
    tokens.updateUser({ ...USER, displayName: 'Rio II' });

    expect(tokens.sessionGeneration()).toBe(generation);
    expect(stored().sessionId).toBe(identity);
    expect(tokens.accessToken()).toBe('renewed');
    expect(tokens.user()?.displayName).toBe('Rio II');
  });

  it('identifies a new login as a new session, even for the same user', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    const generation = tokens.sessionGeneration();

    tokens.save({ ...SESSION, accessToken: 'second', refreshToken: 'other-refresh' });

    expect(tokens.sessionGeneration()).toBe(generation + 1);
    expect(tokens.refreshToken()).toBe('other-refresh');
  });

  it('counts every sign-in and sign-out as a new generation', () => {
    const tokens = TestBed.inject(TokenStorage);

    expect(tokens.sessionGeneration()).toBe(0);

    tokens.save(SESSION);
    expect(tokens.sessionGeneration()).toBe(1);

    tokens.clear();
    expect(tokens.sessionGeneration()).toBe(2);

    tokens.save(SESSION);
    expect(tokens.sessionGeneration()).toBe(3);

    tokens.clear();
    tokens.clear();
    expect(tokens.sessionGeneration()).toBe(4);
  });

  it('refuses a renewal that was issued before the tokens it would replace', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(RENEWED);

    const late = tokens.saveRefresh({ ...SESSION, accessToken: 'late' });

    expect(late).toEqual(RENEWED);
    expect(tokens.accessToken()).toBe('renewed');
    expect(tokens.refreshToken()).toBe('refresh-2');
  });

  it('does not resurrect a session that a renewal lands after', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    tokens.clear();

    expect(tokens.saveRefresh(RENEWED)).toBeNull();
    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('keeps the renewed tokens when a profile update lands after them', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    tokens.saveRefresh(RENEWED);

    tokens.updateUser({ ...USER, email: 'rio@sharpnote.dev' });

    expect(tokens.accessToken()).toBe('renewed');
    expect(tokens.refreshToken()).toBe('refresh-2');
    expect(tokens.user()?.email).toBe('rio@sharpnote.dev');
  });

  it('never updates the profile of another session', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    tokens.save({ ...SESSION, user: OTHER_USER, refreshToken: 'ada-refresh' });

    tokens.updateUser({ ...USER, displayName: 'Rio II' });

    expect(tokens.user()?.displayName).toBe('Ada');
  });

  it('adopts a session another tab signed in', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    const generation = tokens.sessionGeneration();

    otherTab({
      sessionId: 'ada-session',
      session: { ...SESSION, user: OTHER_USER, refreshToken: 'ada-refresh' },
    });

    expect(tokens.user()?.userName).toBe('ada');
    expect(tokens.sessionGeneration()).toBe(generation + 1);
  });

  it('adopts a renewal another tab committed without replacing the session', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    const generation = tokens.sessionGeneration();

    otherTab({ session: RENEWED });

    expect(tokens.accessToken()).toBe('renewed');
    expect(tokens.refreshToken()).toBe('refresh-2');
    expect(tokens.sessionGeneration()).toBe(generation);
  });

  it('adopts a payload written before the envelope instead of overwriting it', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);

    // An older build writes a bare session: it carries no clock, so it cannot be ordered.
    localStorage.setItem(STORAGE_KEY, JSON.stringify(RENEWED));
    tokens.syncFromStorage();

    expect(tokens.accessToken()).toBe('renewed');
    expect(stored().version).toBe(2);
    expect(stored().revision).toBeGreaterThan(0);
    expect(stored().session?.refreshToken).toBe('refresh-2');
  });

  it('keeps its newer state when an event describes an older write', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(RENEWED);
    tokens.updateUser({ ...USER, displayName: 'Rio II' });
    const revision = stored().revision;

    writeStored({
      version: 2,
      revision: revision - 1,
      sessionId: stored().sessionId,
      session: { ...SESSION, user: { ...USER, displayName: 'Rio the stale' } },
    });

    expect(tokens.accessToken()).toBe('renewed');
    expect(tokens.refreshToken()).toBe('refresh-2');
    expect(tokens.user()?.displayName).toBe('Rio II');
    expect(stored().session?.accessToken).toBe('renewed');
    expect(stored().session?.user.displayName).toBe('Rio II');
    expect(stored().revision).toBeGreaterThan(revision);
  });

  it('never lets a write that raced it put older tokens back', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(RENEWED);

    // A profile update committed from the same starting point, before the renewal was visible.
    writeStored({
      version: 2,
      revision: stored().revision,
      sessionId: stored().sessionId,
      session: { ...SESSION, user: { ...USER, displayName: 'Zoe' } },
    });

    expect(tokens.accessToken()).toBe('renewed');
    expect(tokens.user()?.displayName).toBe('Zoe');
    expect(stored().session?.accessToken).toBe('renewed');
    expect(stored().session?.user.displayName).toBe('Zoe');
  });

  it('settles a race it cannot order onto one state', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);

    writeStored({
      version: 2,
      revision: stored().revision,
      sessionId: stored().sessionId,
      session: { ...SESSION, user: { ...USER, displayName: 'Zoe' } },
    });
    const settled = localStorage.getItem(STORAGE_KEY);

    // The same payload again must find nothing left to do, not a reason to answer it.
    writeStored({ ...stored() });

    expect(tokens.user()?.displayName).toBe('Zoe');
    expect(localStorage.getItem(STORAGE_KEY)).toBe(settled);
  });

  it('signs out when another tab removes the payload', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    const generation = tokens.sessionGeneration();

    localStorage.removeItem(STORAGE_KEY);
    window.dispatchEvent(
      new StorageEvent('storage', { key: STORAGE_KEY, newValue: null, storageArea: localStorage }),
    );

    expect(tokens.isAuthenticated()).toBe(false);
    expect(tokens.sessionGeneration()).toBe(generation + 1);
  });

  it('signs out when another tab clears storage altogether', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    const generation = tokens.sessionGeneration();

    localStorage.clear();
    window.dispatchEvent(new StorageEvent('storage', { key: null, storageArea: localStorage }));

    expect(tokens.isAuthenticated()).toBe(false);
    expect(tokens.sessionGeneration()).toBe(generation + 1);
  });

  it('ignores a clear of sessionStorage', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(SESSION));

    sessionStorage.clear();
    window.dispatchEvent(new StorageEvent('storage', { key: null, storageArea: sessionStorage }));

    expect(tokens.accessToken()).toBe('access');
    expect(localStorage.getItem(STORAGE_KEY)).not.toBeNull();
  });

  it('ignores events for other keys and for other storages', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);

    localStorage.setItem('sharpnote.other', 'x');
    window.dispatchEvent(new StorageEvent('storage', { key: 'sharpnote.other', newValue: 'x' }));

    sessionStorage.setItem(STORAGE_KEY, JSON.stringify({ ...SESSION, accessToken: 'elsewhere' }));
    window.dispatchEvent(
      new StorageEvent('storage', {
        key: STORAGE_KEY,
        newValue: sessionStorage.getItem(STORAGE_KEY),
        storageArea: sessionStorage,
      }),
    );

    expect(tokens.accessToken()).toBe('access');
  });

  it('drops a renewal that another tab has already superseded', () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    const generation = tokens.sessionGeneration();

    otherTab({
      sessionId: 'second-session',
      session: {
        ...RENEWED,
        accessToken: 'elsewhere',
        accessTokenExpiresAtUtc: '2099-11-22T00:45:00+00:00',
      },
    });

    // What a refresher does before committing: re-read, notice the session is not the one it
    // started with, and keep the result to itself.
    tokens.syncFromStorage();
    const committed = tokens.saveRefresh(RENEWED);

    expect(tokens.sessionGeneration()).toBe(generation + 1);
    expect(committed?.accessToken).toBe('elsewhere');
    expect(tokens.accessToken()).toBe('elsewhere');
  });

  it('keeps working when storage is disabled', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('storage is disabled');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage is disabled');
    });

    const tokens = TestBed.inject(TokenStorage);

    expect(tokens.isAuthenticated()).toBe(false);

    tokens.save(SESSION);
    expect(tokens.isAuthenticated()).toBe(true);
    expect(tokens.accessToken()).toBe('access');

    tokens.syncFromStorage();
    expect(tokens.isAuthenticated()).toBe(true);

    expect(tokens.saveRefresh(RENEWED)).toEqual(RENEWED);
    expect(tokens.accessTokenNeedsRefresh()).toBe(false);

    tokens.clear();
    expect(tokens.isAuthenticated()).toBe(false);
  });

  it('keeps a sign-in in memory when an older payload cannot be overwritten', () => {
    writeStored({ version: 2, revision: 3, sessionId: 'old-session', session: SESSION });
    const tokens = TestBed.inject(TokenStorage);
    const setItem = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage is full');
    });

    tokens.save({ ...SESSION, user: OTHER_USER, refreshToken: 'ada-refresh' });
    tokens.syncFromStorage();

    expect(tokens.user()?.userName).toBe('ada');
    // The failed write was not retried, and memory did not fall back to what is on disk.
    expect(setItem).toHaveBeenCalledTimes(1);
    expect(stored().sessionId).toBe('old-session');
  });

  it('keeps a sign-out in memory when an older payload cannot be overwritten', () => {
    writeStored({ version: 2, revision: 3, sessionId: 'old-session', session: SESSION });
    const tokens = TestBed.inject(TokenStorage);
    const setItem = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage is full');
    });

    tokens.clear();
    tokens.syncFromStorage();

    expect(tokens.isAuthenticated()).toBe(false);
    expect(setItem).toHaveBeenCalledTimes(1);
    expect(stored().session).not.toBeNull();
  });

  it('publishes again once storage accepts writes', () => {
    writeStored({ version: 2, revision: 3, sessionId: 'old-session', session: SESSION });
    const tokens = TestBed.inject(TokenStorage);
    const setItem = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage is full');
    });

    tokens.clear();
    setItem.mockRestore();
    tokens.save(SESSION);

    expect(stored().session?.accessToken).toBe('access');
    expect(tokens.accessToken()).toBe('access');
  });

  it('runs the action under the cross-tab lock after syncing', async () => {
    const request = vi.fn((name: string, run: (lock: Lock | null) => Promise<unknown>) =>
      Promise.resolve(run(null)),
    );
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    stageStored({ session: RENEWED });

    Object.defineProperty(navigator, 'locks', {
      configurable: true,
      value: { request },
    });

    await expect(tokens.withSessionLock(() => Promise.resolve(tokens.accessToken()))).resolves.toBe(
      'renewed',
    );
    expect(request).toHaveBeenCalledTimes(1);
    expect(request.mock.calls[0]?.[0]).toBe('sharpnote.session');
  });

  it('runs the action without Web Locks and still syncs first', async () => {
    const tokens = TestBed.inject(TokenStorage);

    tokens.save(SESSION);
    stageStored({ session: RENEWED });

    await expect(
      tokens.withSessionLock(() => Promise.resolve(tokens.refreshToken())),
    ).resolves.toBe('refresh-2');
  });
});
