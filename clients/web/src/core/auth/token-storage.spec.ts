import type { AuthSessionResponse, UserProfileResponse } from '../api';
import { tokenStorage } from './token-storage';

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

function stageStored(changes: Partial<Stored>): void {
  localStorage.setItem(STORAGE_KEY, JSON.stringify({ ...stored(), ...changes }));
}

function otherTab(changes: Partial<Stored>): void {
  writeStored({ ...stored(), revision: stored().revision + 1, ...changes });
}

describe('tokenStorage', () => {
  beforeEach(() => {
    localStorage.clear();
    Reflect.deleteProperty(navigator, 'locks');
    tokenStorage.resetForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
    Reflect.deleteProperty(navigator, 'locks');
  });

  it('persists and restores the session', () => {
    tokenStorage.save(SESSION);

    expect(localStorage.getItem(STORAGE_KEY)).toContain('"accessToken":"access"');
    expect(stored().sessionId).not.toBeNull();

    tokenStorage.resetForTest();

    expect(tokenStorage.user()?.userName).toBe('rio');
    expect(tokenStorage.isAuthenticated()).toBe(true);
    expect(tokenStorage.accessToken()).toBe('access');
  });

  it('restores a payload without rewriting it', () => {
    localStorage.setItem(
      STORAGE_KEY,
      JSON.stringify({ version: 2, revision: 7, sessionId: 'session-a', session: SESSION }),
    );
    const untouched = localStorage.getItem(STORAGE_KEY);

    tokenStorage.resetForTest();

    expect(tokenStorage.isAuthenticated()).toBe(true);
    expect(localStorage.getItem(STORAGE_KEY)).toBe(untouched);
  });

  it('restores a payload written before sessions were identified', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify(SESSION));
    tokenStorage.resetForTest();

    expect(tokenStorage.user()?.userName).toBe('rio');
    expect(tokenStorage.saveRefresh(RENEWED)).toEqual(RENEWED);
    expect(stored().version).toBe(2);
    expect(typeof stored().sessionId).toBe('string');
    expect(stored().session?.refreshToken).toBe('refresh-2');
  });

  it('forgets the tokens on clear', () => {
    tokenStorage.save(SESSION);
    tokenStorage.clear();

    expect(tokenStorage.isAuthenticated()).toBe(false);
    expect(localStorage.getItem(STORAGE_KEY)).not.toContain('access');
    expect(stored().session).toBeNull();
  });

  it('treats a half-written payload as signed out', () => {
    localStorage.setItem(STORAGE_KEY, JSON.stringify({ accessToken: 'access' }));
    tokenStorage.resetForTest();

    expect(tokenStorage.isAuthenticated()).toBe(false);
    expect(tokenStorage.user()).toBeNull();
    expect(tokenStorage.accessToken()).toBeNull();
  });

  it('treats unparsable storage as signed out', () => {
    localStorage.setItem(STORAGE_KEY, 'not json');
    tokenStorage.resetForTest();

    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('treats a session whose refresh token expired as signed out, for every tab', () => {
    localStorage.setItem(
      STORAGE_KEY,
      JSON.stringify({ ...SESSION, refreshTokenExpiresAtUtc: '2020-01-01T00:00:00+00:00' }),
    );
    tokenStorage.resetForTest();

    expect(tokenStorage.isAuthenticated()).toBe(false);
    expect(stored().session).toBeNull();
  });

  it('knows when the access token is worth renewing', () => {
    tokenStorage.save({ ...SESSION, accessTokenExpiresAtUtc: STALE });
    expect(tokenStorage.accessTokenNeedsRefresh()).toBe(true);

    tokenStorage.save(SESSION);
    expect(tokenStorage.accessTokenNeedsRefresh()).toBe(false);
    expect(tokenStorage.refreshTokenExpired()).toBe(false);
  });

  it('keeps the session identity across a renewal and across a profile update', () => {
    tokenStorage.save(SESSION);
    const generation = tokenStorage.sessionGeneration();
    const identity = stored().sessionId;

    tokenStorage.saveRefresh(RENEWED);
    tokenStorage.updateUser({ ...USER, displayName: 'Rio II' });

    expect(tokenStorage.sessionGeneration()).toBe(generation);
    expect(stored().sessionId).toBe(identity);
    expect(tokenStorage.accessToken()).toBe('renewed');
    expect(tokenStorage.user()?.displayName).toBe('Rio II');
  });

  it('identifies a new login as a new session, even for the same user', () => {
    tokenStorage.save(SESSION);
    const generation = tokenStorage.sessionGeneration();

    tokenStorage.save({ ...SESSION, accessToken: 'second', refreshToken: 'other-refresh' });

    expect(tokenStorage.sessionGeneration()).toBe(generation + 1);
    expect(tokenStorage.refreshToken()).toBe('other-refresh');
  });

  it('counts every sign-in and sign-out as a new generation', () => {
    expect(tokenStorage.sessionGeneration()).toBe(0);

    tokenStorage.save(SESSION);
    expect(tokenStorage.sessionGeneration()).toBe(1);

    tokenStorage.clear();
    expect(tokenStorage.sessionGeneration()).toBe(2);

    tokenStorage.save(SESSION);
    expect(tokenStorage.sessionGeneration()).toBe(3);

    tokenStorage.clear();
    tokenStorage.clear();
    expect(tokenStorage.sessionGeneration()).toBe(4);
  });

  it('refuses a renewal that was issued before the tokens it would replace', () => {
    tokenStorage.save(RENEWED);

    const late = tokenStorage.saveRefresh({ ...SESSION, accessToken: 'late' });

    expect(late).toEqual(RENEWED);
    expect(tokenStorage.accessToken()).toBe('renewed');
    expect(tokenStorage.refreshToken()).toBe('refresh-2');
  });

  it('does not resurrect a session that a renewal lands after', () => {
    tokenStorage.save(SESSION);
    tokenStorage.clear();

    expect(tokenStorage.saveRefresh(RENEWED)).toBeNull();
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('keeps the renewed tokens when a profile update lands after them', () => {
    tokenStorage.save(SESSION);
    tokenStorage.saveRefresh(RENEWED);

    tokenStorage.updateUser({ ...USER, email: 'rio@sharpnote.dev' });

    expect(tokenStorage.accessToken()).toBe('renewed');
    expect(tokenStorage.refreshToken()).toBe('refresh-2');
    expect(tokenStorage.user()?.email).toBe('rio@sharpnote.dev');
  });

  it('never updates the profile of another session', () => {
    tokenStorage.save(SESSION);
    tokenStorage.save({ ...SESSION, user: OTHER_USER, refreshToken: 'ada-refresh' });

    tokenStorage.updateUser({ ...USER, displayName: 'Rio II' });

    expect(tokenStorage.user()?.displayName).toBe('Ada');
  });

  it('adopts a session another tab signed in', () => {
    tokenStorage.save(SESSION);
    const generation = tokenStorage.sessionGeneration();

    otherTab({
      sessionId: 'ada-session',
      session: { ...SESSION, user: OTHER_USER, refreshToken: 'ada-refresh' },
    });

    expect(tokenStorage.user()?.userName).toBe('ada');
    expect(tokenStorage.sessionGeneration()).toBe(generation + 1);
  });

  it('adopts a renewal another tab committed without replacing the session', () => {
    tokenStorage.save(SESSION);
    const generation = tokenStorage.sessionGeneration();

    otherTab({ session: RENEWED });

    expect(tokenStorage.accessToken()).toBe('renewed');
    expect(tokenStorage.refreshToken()).toBe('refresh-2');
    expect(tokenStorage.sessionGeneration()).toBe(generation);
  });

  it('adopts a payload written before the envelope instead of overwriting it', () => {
    tokenStorage.save(SESSION);

    localStorage.setItem(STORAGE_KEY, JSON.stringify(RENEWED));
    tokenStorage.syncFromStorage();

    expect(tokenStorage.accessToken()).toBe('renewed');
    expect(stored().version).toBe(2);
    expect(stored().revision).toBeGreaterThan(0);
    expect(stored().session?.refreshToken).toBe('refresh-2');
  });

  it('keeps its newer state when an event describes an older write', () => {
    tokenStorage.save(RENEWED);
    tokenStorage.updateUser({ ...USER, displayName: 'Rio II' });
    const revision = stored().revision;

    writeStored({
      version: 2,
      revision: revision - 1,
      sessionId: stored().sessionId,
      session: { ...SESSION, user: { ...USER, displayName: 'Rio the stale' } },
    });

    expect(tokenStorage.accessToken()).toBe('renewed');
    expect(tokenStorage.refreshToken()).toBe('refresh-2');
    expect(tokenStorage.user()?.displayName).toBe('Rio II');
    expect(stored().session?.accessToken).toBe('renewed');
    expect(stored().session?.user.displayName).toBe('Rio II');
    expect(stored().revision).toBeGreaterThan(revision);
  });

  it('never lets a write that raced it put older tokens back', () => {
    tokenStorage.save(RENEWED);

    writeStored({
      version: 2,
      revision: stored().revision,
      sessionId: stored().sessionId,
      session: { ...SESSION, user: { ...USER, displayName: 'Zoe' } },
    });

    expect(tokenStorage.accessToken()).toBe('renewed');
    expect(tokenStorage.user()?.displayName).toBe('Zoe');
    expect(stored().session?.accessToken).toBe('renewed');
    expect(stored().session?.user.displayName).toBe('Zoe');
  });

  it('settles a race it cannot order onto one state', () => {
    tokenStorage.save(SESSION);

    writeStored({
      version: 2,
      revision: stored().revision,
      sessionId: stored().sessionId,
      session: { ...SESSION, user: { ...USER, displayName: 'Zoe' } },
    });
    const settled = localStorage.getItem(STORAGE_KEY);

    writeStored({ ...stored() });

    expect(tokenStorage.user()?.displayName).toBe('Zoe');
    expect(localStorage.getItem(STORAGE_KEY)).toBe(settled);
  });

  it('signs out when another tab removes the payload', () => {
    tokenStorage.save(SESSION);
    const generation = tokenStorage.sessionGeneration();

    localStorage.removeItem(STORAGE_KEY);
    window.dispatchEvent(
      new StorageEvent('storage', { key: STORAGE_KEY, newValue: null, storageArea: localStorage }),
    );

    expect(tokenStorage.isAuthenticated()).toBe(false);
    expect(tokenStorage.sessionGeneration()).toBe(generation + 1);
  });

  it('signs out when another tab clears storage altogether', () => {
    tokenStorage.save(SESSION);
    const generation = tokenStorage.sessionGeneration();

    localStorage.clear();
    window.dispatchEvent(new StorageEvent('storage', { key: null, storageArea: localStorage }));

    expect(tokenStorage.isAuthenticated()).toBe(false);
    expect(tokenStorage.sessionGeneration()).toBe(generation + 1);
  });

  it('ignores a clear of sessionStorage', () => {
    tokenStorage.save(SESSION);
    sessionStorage.setItem(STORAGE_KEY, JSON.stringify(SESSION));

    sessionStorage.clear();
    window.dispatchEvent(new StorageEvent('storage', { key: null, storageArea: sessionStorage }));

    expect(tokenStorage.accessToken()).toBe('access');
    expect(localStorage.getItem(STORAGE_KEY)).not.toBeNull();
  });

  it('ignores events for other keys and for other storages', () => {
    tokenStorage.save(SESSION);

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

    expect(tokenStorage.accessToken()).toBe('access');
  });

  it('drops a renewal that another tab has already superseded', () => {
    tokenStorage.save(SESSION);
    const generation = tokenStorage.sessionGeneration();

    otherTab({
      sessionId: 'second-session',
      session: {
        ...RENEWED,
        accessToken: 'elsewhere',
        accessTokenExpiresAtUtc: '2099-11-22T00:45:00+00:00',
      },
    });

    tokenStorage.syncFromStorage();
    const committed = tokenStorage.saveRefresh(RENEWED);

    expect(tokenStorage.sessionGeneration()).toBe(generation + 1);
    expect(committed?.accessToken).toBe('elsewhere');
    expect(tokenStorage.accessToken()).toBe('elsewhere');
  });

  it('keeps working when storage is disabled', () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new Error('storage is disabled');
    });
    vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage is disabled');
    });

    tokenStorage.resetForTest();

    expect(tokenStorage.isAuthenticated()).toBe(false);

    tokenStorage.save(SESSION);
    expect(tokenStorage.isAuthenticated()).toBe(true);
    expect(tokenStorage.accessToken()).toBe('access');

    tokenStorage.syncFromStorage();
    expect(tokenStorage.isAuthenticated()).toBe(true);

    expect(tokenStorage.saveRefresh(RENEWED)).toEqual(RENEWED);
    expect(tokenStorage.accessTokenNeedsRefresh()).toBe(false);

    tokenStorage.clear();
    expect(tokenStorage.isAuthenticated()).toBe(false);
  });

  it('keeps a sign-in in memory when an older payload cannot be overwritten', () => {
    writeStored({ version: 2, revision: 3, sessionId: 'old-session', session: SESSION });
    tokenStorage.resetForTest();
    const setItem = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage is full');
    });

    tokenStorage.save({ ...SESSION, user: OTHER_USER, refreshToken: 'ada-refresh' });
    tokenStorage.syncFromStorage();

    expect(tokenStorage.user()?.userName).toBe('ada');
    expect(setItem).toHaveBeenCalledTimes(1);
    expect(stored().sessionId).toBe('old-session');
  });

  it('keeps a sign-out in memory when an older payload cannot be overwritten', () => {
    writeStored({ version: 2, revision: 3, sessionId: 'old-session', session: SESSION });
    tokenStorage.resetForTest();
    const setItem = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage is full');
    });

    tokenStorage.clear();
    tokenStorage.syncFromStorage();

    expect(tokenStorage.isAuthenticated()).toBe(false);
    expect(setItem).toHaveBeenCalledTimes(1);
    expect(stored().session).not.toBeNull();
  });

  it('publishes again once storage accepts writes', () => {
    writeStored({ version: 2, revision: 3, sessionId: 'old-session', session: SESSION });
    tokenStorage.resetForTest();
    const setItem = vi.spyOn(Storage.prototype, 'setItem').mockImplementation(() => {
      throw new Error('storage is full');
    });

    tokenStorage.clear();
    setItem.mockRestore();
    tokenStorage.save(SESSION);

    expect(stored().session?.accessToken).toBe('access');
    expect(tokenStorage.accessToken()).toBe('access');
  });

  it('runs the action under the cross-tab lock after syncing', async () => {
    const request = vi.fn((_name: string, run: (lock: Lock | null) => Promise<unknown>) =>
      Promise.resolve(run(null)),
    );

    tokenStorage.save(SESSION);
    stageStored({ session: RENEWED });

    Object.defineProperty(navigator, 'locks', {
      configurable: true,
      value: { request },
    });

    await expect(
      tokenStorage.withSessionLock(() => Promise.resolve(tokenStorage.accessToken())),
    ).resolves.toBe('renewed');
    expect(request).toHaveBeenCalledTimes(1);
    expect(request.mock.calls[0]?.[0]).toBe('sharpnote.session');
  });

  it('runs the action without Web Locks and still syncs first', async () => {
    tokenStorage.save(SESSION);
    stageStored({ session: RENEWED });

    await expect(
      tokenStorage.withSessionLock(() => Promise.resolve(tokenStorage.refreshToken())),
    ).resolves.toBe('refresh-2');
  });
});
