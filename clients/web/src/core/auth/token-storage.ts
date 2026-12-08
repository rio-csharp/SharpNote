import { create } from 'zustand';
import type { AuthSessionResponse, UserProfileResponse } from '../api';

const STORAGE_KEY = 'sharpnote.session';
// One lock for the whole session: whoever holds it may spend the refresh token.
const LOCK_NAME = 'sharpnote.session';
// A token that expires while a request is in flight is worth renewing up front.
const ACCESS_TOKEN_SKEW_MS = 30_000;
const ENVELOPE_VERSION = 2;

/**
 * What lives under `sharpnote.session`. The revision is a logical clock: every write takes
 * `max(seen) + 1`, so a tab can order writes it did not make and ignore the ones that lost.
 */
interface PersistedSession {
  version: number;
  revision: number;
  sessionId: string | null;
  session: AuthSessionResponse | null;
}

function expired(isoDate: string): boolean {
  const expiresAt = Date.parse(isoDate);

  return Number.isNaN(expiresAt) || expiresAt <= Date.now();
}

function asSession(value: unknown): AuthSessionResponse | null {
  const candidate = value as Partial<AuthSessionResponse> | null;
  const user = candidate?.user as Partial<UserProfileResponse> | undefined;

  const usable =
    typeof candidate?.accessToken === 'string' &&
    typeof candidate.refreshToken === 'string' &&
    typeof candidate.accessTokenExpiresAtUtc === 'string' &&
    typeof candidate.refreshTokenExpiresAtUtc === 'string' &&
    typeof user?.id === 'string' &&
    typeof user.userName === 'string' &&
    typeof user.email === 'string' &&
    typeof user.displayName === 'string' &&
    typeof user.createdAtUtc === 'string';

  // Anything else is a half-written or pre-1.0 payload: treat it as signed out rather than
  // as a session with missing tokens, which would trap the visitor on the guest-less shell.
  return usable ? (candidate as AuthSessionResponse) : null;
}

function asRevision(value: unknown): number {
  return typeof value === 'number' && Number.isFinite(value) ? value : 0;
}

function identityOf(session: AuthSessionResponse, sessionId: unknown): string {
  return typeof sessionId === 'string' ? sessionId : legacySessionId(session);
}

function asPersisted(value: unknown): PersistedSession {
  const envelope = value as Partial<PersistedSession> | null;

  if (envelope?.version === ENVELOPE_VERSION) {
    const session = envelope.session === null ? null : asSession(envelope.session);

    return {
      version: ENVELOPE_VERSION,
      revision: asRevision(envelope.revision),
      sessionId: session === null ? null : identityOf(session, envelope.sessionId),
      session,
    };
  }

  // A payload from before the envelope existed: a bare session, or a half-written object that
  // must not be trusted. Its identity is derived from its contents so every tab agrees on it.
  const session = asSession(value);

  return {
    version: ENVELOPE_VERSION,
    revision: 0,
    sessionId: session !== null ? legacySessionId(session) : null,
    session,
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

function sameSession(left: AuthSessionResponse | null, right: AuthSessionResponse | null): boolean {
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

function issuedBefore(incoming: AuthSessionResponse, held: AuthSessionResponse): boolean {
  const next = Date.parse(incoming.accessTokenExpiresAtUtc);
  const current = Date.parse(held.accessTokenExpiresAtUtc);

  if (Number.isNaN(next) || Number.isNaN(current)) {
    return false;
  }

  if (next !== current) {
    return next < current;
  }

  const nextRefresh = Date.parse(incoming.refreshTokenExpiresAtUtc);
  const currentRefresh = Date.parse(held.refreshTokenExpiresAtUtc);

  return (
    !Number.isNaN(nextRefresh) && !Number.isNaN(currentRefresh) && nextRefresh < currentRefresh
  );
}

function newestTokens(held: AuthSessionResponse, other: AuthSessionResponse): AuthSessionResponse {
  return issuedBefore(other, held)
    ? held
    : {
        ...held,
        accessToken: other.accessToken,
        accessTokenExpiresAtUtc: other.accessTokenExpiresAtUtc,
        refreshToken: other.refreshToken,
        refreshTokenExpiresAtUtc: other.refreshTokenExpiresAtUtc,
      };
}

function newerProfile(held: UserProfileResponse, other: UserProfileResponse): UserProfileResponse {
  return JSON.stringify(other) > JSON.stringify(held) ? other : held;
}

/**
 * Combines two writes made from the same starting point. Both tabs must reach the same answer here,
 * otherwise each would answer the other's write with a fresh one and never settle.
 */
function mergeWrites(held: AuthSessionResponse, other: AuthSessionResponse): AuthSessionResponse {
  return { ...newestTokens(held, other), user: newerProfile(held.user, other.user) };
}

function hash(value: string): string {
  let result = 0x811c9dc5;

  for (let index = 0; index < value.length; index += 1) {
    result ^= value.charCodeAt(index);
    result = Math.imul(result, 0x01000193);
  }

  return (result >>> 0).toString(16);
}

function legacySessionId(session: AuthSessionResponse): string {
  return `legacy-${hash(`${session.user.id}\n${session.refreshToken}`)}`;
}

function newSessionId(): string {
  return (
    globalThis.crypto?.randomUUID?.() ??
    `local-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`
  );
}

export interface TokenStoreState {
  session: AuthSessionResponse | null;
}

export const useTokenStore = create<TokenStoreState>(() => ({
  session: null,
}));

class TokenStorageImpl {
  private sessionId: string | null = null;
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

  private setState(session: AuthSessionResponse | null): void {
    useTokenStore.setState({ session });
  }

  user(): UserProfileResponse | null {
    return this.state()?.user ?? null;
  }

  isAuthenticated(): boolean {
    return this.state() !== null;
  }

  accessToken(): string | null {
    return this.state()?.accessToken ?? null;
  }

  refreshToken(): string | null {
    return this.state()?.refreshToken ?? null;
  }

  sessionGeneration(): number {
    return this.generation;
  }

  /** Starts a session: a login or registration. Never a renewal. */
  save(session: AuthSessionResponse): void {
    const held = this.state();
    const own =
      this.sessionId !== null && held !== null && held.refreshToken === session.refreshToken;

    if (own && sameSession(held, session)) {
      return;
    }

    this.commit(session, own ? this.sessionId : newSessionId());
  }

  saveRefresh(session: AuthSessionResponse): AuthSessionResponse | null {
    const held = this.state();

    if (held === null || this.sessionId === null) {
      return null;
    }

    if (sameSession(held, session)) {
      return held;
    }

    if (session.user.id !== held.user.id || issuedBefore(session, held)) {
      return held;
    }

    this.commit(session, this.sessionId);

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

    this.commit({ ...held, user }, this.sessionId);
  }

  clear(): void {
    if (this.sessionId === null && this.state() === null) {
      return;
    }

    this.commit(null, null);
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

    if (persisted.revision === 0 && this.revision > 0) {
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

      if (sameSession(persisted.session, this.state())) {
        return;
      }

      const held = this.state();

      if (held !== null && persisted.session !== null) {
        this.commit(mergeWrites(held, persisted.session), this.sessionId);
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

    const renewed: T = await locks.request(LOCK_NAME, async () => {
      this.syncFromStorage();

      return action();
    });

    return renewed;
  }

  accessTokenNeedsRefresh(): boolean {
    const expiresAt = Date.parse(this.state()?.accessTokenExpiresAtUtc ?? '');

    return Number.isNaN(expiresAt) || expiresAt - ACCESS_TOKEN_SKEW_MS <= Date.now();
  }

  refreshTokenExpired(): boolean {
    const expiresAt = this.state()?.refreshTokenExpiresAtUtc;

    return expiresAt === undefined || expired(expiresAt);
  }

  resetForTest(): void {
    this.sessionId = null;
    this.revision = 0;
    this.generation = 0;
    this.stored = true;
    this.setState(null);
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
    this.setState(persisted.session);

    if (persisted.session !== null && expired(persisted.session.refreshTokenExpiresAtUtc)) {
      this.clear();
    }
  }

  private commit(session: AuthSessionResponse | null, sessionId: string | null): void {
    const replaced = sessionId !== this.sessionId;

    this.sessionId = sessionId;
    this.setState(session);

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
      session: this.state(),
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

    this.sessionId = persisted.sessionId;
    this.setState(persisted.session);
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

    if (this.sessionId === null && this.state() === null) {
      return;
    }

    this.sessionId = null;
    this.setState(null);
    this.generation += 1;
  }

  private recover(persisted: PersistedSession): void {
    const held = this.state();

    if (held !== null && persisted.session !== null && persisted.sessionId === this.sessionId) {
      this.commit(newestTokens(held, persisted.session), this.sessionId);
      return;
    }

    this.commit(held, this.sessionId);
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
      return { version: ENVELOPE_VERSION, revision: 0, sessionId: null, session: null };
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
