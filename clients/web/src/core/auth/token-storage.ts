import { create } from 'zustand';
import type { AuthSessionResponse, UserProfileResponse } from '../api';

const STORAGE_KEY = 'sharpnote.session';
const LOCK_NAME = 'sharpnote.session';
const ACCESS_TOKEN_SKEW_MS = 30_000;
const ENVELOPE_VERSION = 3;

export interface PersistedRefresh {
  refreshToken: string;
  refreshTokenExpiresAtUtc: string;
}

interface PersistedSession {
  version: number;
  revision: number;
  sessionId: string | null;
  refresh: PersistedRefresh | null;
  legacy?: boolean;
}

function expired(isoDate: string): boolean {
  const expiresAt = Date.parse(isoDate);

  return Number.isNaN(expiresAt) || expiresAt <= Date.now();
}

function asRefresh(value: unknown): PersistedRefresh | null {
  const candidate = value as Partial<PersistedRefresh> | null;

  if (
    typeof candidate?.refreshToken === 'string' &&
    typeof candidate.refreshTokenExpiresAtUtc === 'string'
  ) {
    return {
      refreshToken: candidate.refreshToken,
      refreshTokenExpiresAtUtc: candidate.refreshTokenExpiresAtUtc,
    };
  }

  return null;
}

function asRevision(value: unknown): number {
  return typeof value === 'number' && Number.isFinite(value) ? value : 0;
}

function legacySessionId(refresh: PersistedRefresh, userId?: string): string {
  return `legacy-${hash(`${userId ?? ''}\n${refresh.refreshToken}`)}`;
}

function asPersisted(value: unknown): PersistedSession {
  const envelope = value as {
    version?: unknown;
    revision?: unknown;
    sessionId?: unknown;
    refresh?: unknown;
    session?: unknown;
  } | null;

  if (envelope?.version === ENVELOPE_VERSION) {
    const refresh = envelope.refresh === null ? null : asRefresh(envelope.refresh);

    return {
      version: ENVELOPE_VERSION,
      revision: asRevision(envelope.revision),
      sessionId:
        refresh === null
          ? null
          : typeof envelope.sessionId === 'string'
            ? envelope.sessionId
            : legacySessionId(refresh),
      refresh,
    };
  }

  if (envelope?.version === 2) {
    const legacy = envelope.session as Partial<AuthSessionResponse> | null;
    const refresh = asRefresh(legacy);

    return {
      version: ENVELOPE_VERSION,
      revision: asRevision(envelope.revision),
      sessionId:
        refresh === null
          ? null
          : typeof envelope.sessionId === 'string'
            ? envelope.sessionId
            : legacySessionId(refresh, legacy?.user?.id),
      refresh,
    };
  }

  const raw = value as Partial<AuthSessionResponse> | null;
  const refresh = asRefresh(raw);

  return {
    version: ENVELOPE_VERSION,
    revision: 0,
    sessionId: refresh !== null ? legacySessionId(refresh, raw?.user?.id) : null,
    refresh,
    legacy: true,
  };
}

function sameUser(left: UserProfileResponse, right: UserProfileResponse): boolean {
  return (
    left.id === right.id &&
    left.userName === right.userName &&
    left.email === right.email &&
    left.displayName === right.displayName &&
    left.createdAtUtc === right.createdAtUtc
  );
}

function sameRefresh(left: PersistedRefresh | null, right: PersistedRefresh | null): boolean {
  if (left === null || right === null) {
    return left === right;
  }

  return (
    left.refreshToken === right.refreshToken &&
    left.refreshTokenExpiresAtUtc === right.refreshTokenExpiresAtUtc
  );
}

function sameSession(
  left: AuthSessionResponse | null,
  right: AuthSessionResponse | null,
): boolean {
  if (left === null || right === null) {
    return left === right;
  }

  return (
    left.accessToken === right.accessToken &&
    left.accessTokenExpiresAtUtc === right.accessTokenExpiresAtUtc &&
    left.refreshToken === right.refreshToken &&
    left.refreshTokenExpiresAtUtc === right.refreshTokenExpiresAtUtc &&
    sameUser(left.user, right.user)
  );
}

function issuedBeforeRefresh(incoming: PersistedRefresh, held: PersistedRefresh): boolean {
  const next = Date.parse(incoming.refreshTokenExpiresAtUtc);
  const current = Date.parse(held.refreshTokenExpiresAtUtc);

  if (!Number.isNaN(next) && !Number.isNaN(current) && next !== current) {
    return next < current;
  }

  return incoming.refreshToken < held.refreshToken;
}

function issuedBefore(incoming: AuthSessionResponse, held: AuthSessionResponse): boolean {
  const next = Date.parse(incoming.accessTokenExpiresAtUtc);
  const current = Date.parse(held.accessTokenExpiresAtUtc);

  if (!Number.isNaN(next) && !Number.isNaN(current) && next !== current) {
    return next < current;
  }

  return issuedBeforeRefresh(incoming, held);
}

function newerRefresh(held: PersistedRefresh, other: PersistedRefresh): PersistedRefresh {
  return issuedBeforeRefresh(other, held) ? held : other;
}

function toPersistedRefresh(session: AuthSessionResponse | null): PersistedRefresh | null {
  return session === null
    ? null
    : {
        refreshToken: session.refreshToken,
        refreshTokenExpiresAtUtc: session.refreshTokenExpiresAtUtc,
      };
}

function hash(value: string): string {
  let result = 0x811c9dc5;

  for (let index = 0; index < value.length; index += 1) {
    result ^= value.charCodeAt(index);
    result = Math.imul(result, 0x01000193);
  }

  return (result >>> 0).toString(16);
}

function newSessionId(): string {
  return (
    globalThis.crypto?.randomUUID?.() ??
    `local-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`
  );
}

export interface TokenStoreState {
  session: AuthSessionResponse | null;
  user: UserProfileResponse | null;
  hasRefreshSession: boolean;
  sessionId: string | null;
}

export const useTokenStore = create<TokenStoreState>(() => ({
  session: null,
  user: null,
  hasRefreshSession: false,
  sessionId: null,
}));

class TokenStorageImpl {
  private sessionId: string | null = null;
  private refresh: PersistedRefresh | null = null;
  private revision = 0;
  private generation = 0;
  private stored = true;

  constructor() {
    this.restore();

    if (typeof window === 'undefined') {
      return;
    }

    window.addEventListener('storage', (event: StorageEvent) => this.receive(event));
  }

  private state(): AuthSessionResponse | null {
    return useTokenStore.getState().session;
  }

  private setState(
    session: AuthSessionResponse | null,
    refresh: PersistedRefresh | null,
    user: UserProfileResponse | null = session?.user ?? null,
  ): void {
    this.refresh = refresh;
    useTokenStore.setState({
      session,
      user: session === null && (this.sessionId === null || refresh === null) ? null : user,
      hasRefreshSession: refresh !== null,
      sessionId: this.sessionId,
    });
  }

  user(): UserProfileResponse | null {
    return useTokenStore.getState().user;
  }

  isAuthenticated(): boolean {
    return this.state() !== null || this.refresh !== null;
  }

  accessToken(): string | null {
    return this.state()?.accessToken ?? null;
  }

  refreshToken(): string | null {
    return this.state()?.refreshToken ?? this.refresh?.refreshToken ?? null;
  }

  sessionGeneration(): number {
    return this.generation;
  }

  save(session: AuthSessionResponse): void {
    const held = this.state();
    const own =
      this.sessionId !== null && held !== null && held.refreshToken === session.refreshToken;

    if (own && sameSession(held, session)) {
      return;
    }

    this.commit(session, toPersistedRefresh(session), own ? this.sessionId : newSessionId());
  }

  saveRefresh(session: AuthSessionResponse): AuthSessionResponse | null {
    const held = this.state();

    if (this.refresh === null || this.sessionId === null) {
      return null;
    }

    if (held !== null) {
      if (sameSession(held, session)) {
        return held;
      }

      if (session.user.id !== held.user.id || issuedBefore(session, held)) {
        return held;
      }
    } else if (issuedBeforeRefresh(session, this.refresh)) {
      return null;
    }

    this.commit(session, toPersistedRefresh(session), this.sessionId);

    return session;
  }

  updateUser(user: UserProfileResponse): void {
    const held = this.state();

    if (held === null) {
      return;
    }

    if (held.user.id !== user.id || sameUser(held.user, user)) {
      return;
    }

    this.commit({ ...held, user }, this.refresh, this.sessionId);
  }

  clear(): void {
    if (this.sessionId === null && this.state() === null && this.refresh === null) {
      return;
    }

    this.commit(null, null, null);
  }

  syncFromStorage(): void {
    const persisted = this.read();

    if (persisted === 'unavailable') {
      return;
    }

    if (persisted === null) {
      this.adoptCleared();
      return;
    }

    if (!this.stored && persisted.revision < this.revision) {
      return;
    }

    if (persisted.legacy && this.revision > 0) {
      this.adopt(persisted);
      this.persist();
      return;
    }

    if (persisted.revision < this.revision) {
      this.recover(persisted);
      return;
    }

    if (persisted.revision === this.revision) {
      if (persisted.sessionId !== this.sessionId) {
        this.adopt(persisted);
        return;
      }

      if (sameRefresh(persisted.refresh, this.refresh)) {
        return;
      }

      if (this.refresh !== null && persisted.refresh !== null) {
        const merged = newerRefresh(this.refresh, persisted.refresh);
        const held = this.state();
        const nextSession =
          held !== null && merged.refreshToken === held.refreshToken ? held : null;
        this.commit(nextSession, merged, this.sessionId);
        return;
      }
    }

    this.adopt(persisted);
  }

  async withSessionLock<T>(action: () => Promise<T>): Promise<T> {
    const locks: LockManager | undefined = globalThis.navigator?.locks;

    if (!locks) {
      this.syncFromStorage();

      return action();
    }

    return locks.request(LOCK_NAME, async () => {
      this.syncFromStorage();

      return action();
    });
  }

  accessTokenNeedsRefresh(): boolean {
    const session = this.state();
    if (session === null) {
      return true;
    }

    const expiresAt = Date.parse(session.accessTokenExpiresAtUtc);

    return Number.isNaN(expiresAt) || expiresAt - ACCESS_TOKEN_SKEW_MS <= Date.now();
  }

  refreshTokenExpired(): boolean {
    const expiresAt = this.refresh?.refreshTokenExpiresAtUtc;

    return expiresAt === undefined || expired(expiresAt);
  }

  resetForTest(): void {
    this.sessionId = null;
    this.refresh = null;
    this.revision = 0;
    this.generation = 0;
    this.stored = true;
    this.setState(null, null);
    this.restore();
  }

  private restore(): void {
    const persisted = this.read();

    if (persisted === 'unavailable') {
      this.stored = false;
      return;
    }

    if (persisted === null) {
      return;
    }

    this.revision = persisted.revision;
    this.sessionId = persisted.sessionId;
    this.setState(null, persisted.refresh);

    if (persisted.refresh !== null && expired(persisted.refresh.refreshTokenExpiresAtUtc)) {
      this.clear();
    }
  }

  private commit(
    session: AuthSessionResponse | null,
    refresh: PersistedRefresh | null,
    sessionId: string | null,
  ): void {
    const replaced = sessionId !== this.sessionId;

    this.sessionId = sessionId;
    this.setState(session, refresh);

    if (replaced) {
      this.generation += 1;
    }

    this.persist();
  }

  private persist(): void {
    this.revision = Math.max(this.revision, this.peerRevision()) + 1;
    this.stored = this.write({
      version: ENVELOPE_VERSION,
      revision: this.revision,
      sessionId: this.sessionId,
      refresh: this.refresh,
    });
  }

  private peerRevision(): number {
    const persisted = this.read();

    return persisted === null || persisted === 'unavailable' ? 0 : persisted.revision;
  }

  private receive(event: StorageEvent): void {
    if (event.key !== null && event.key !== STORAGE_KEY) {
      return;
    }

    if (!this.isSharedStorage(event)) {
      return;
    }

    this.syncFromStorage();
  }

  private isSharedStorage(event: StorageEvent): boolean {
    try {
      return event.storageArea === null || event.storageArea === localStorage;
    } catch {
      return false;
    }
  }

  private adopt(persisted: PersistedSession): void {
    const replaced = persisted.sessionId !== this.sessionId;
    const held = this.state();
    const keepSession =
      !replaced &&
      held !== null &&
      persisted.refresh !== null &&
      held.refreshToken === persisted.refresh.refreshToken;
    const preservedUser = !replaced ? (held?.user ?? useTokenStore.getState().user) : null;

    this.sessionId = persisted.sessionId;
    this.setState(keepSession ? held : null, persisted.refresh, preservedUser);
    this.revision = persisted.revision;
    this.stored = true;

    if (replaced) {
      this.generation += 1;
    }
  }

  private adoptCleared(): void {
    if (!this.stored) {
      return;
    }

    this.revision = 0;

    if (this.sessionId === null && this.state() === null && this.refresh === null) {
      return;
    }

    this.sessionId = null;
    this.setState(null, null);
    this.generation += 1;
  }

  private recover(persisted: PersistedSession): void {
    const heldRefresh = this.refresh;
    const heldSession = this.state();

    if (heldRefresh !== null && persisted.refresh !== null && persisted.sessionId === this.sessionId) {
      const merged = newerRefresh(heldRefresh, persisted.refresh);
      const nextSession =
        heldSession !== null && merged.refreshToken === heldSession.refreshToken
          ? heldSession
          : null;
      this.commit(nextSession, merged, this.sessionId);
      return;
    }

    this.commit(heldSession, heldRefresh, this.sessionId);
  }

  private read(): PersistedSession | 'unavailable' | null {
    let raw: string | null;

    try {
      raw = localStorage.getItem(STORAGE_KEY);
    } catch {
      return 'unavailable';
    }

    if (raw === null) {
      return null;
    }

    try {
      return asPersisted(JSON.parse(raw));
    } catch {
      return { version: ENVELOPE_VERSION, revision: 0, sessionId: null, refresh: null };
    }
  }

  private write(persisted: PersistedSession): boolean {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(persisted));

      return true;
    } catch {
      return false;
    }
  }
}

export const tokenStorage = new TokenStorageImpl();
