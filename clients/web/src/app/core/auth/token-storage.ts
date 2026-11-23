import { computed, DestroyRef, inject, Service, signal } from '@angular/core';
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
  /** Identity of the session: survives renewal, changes when the session itself is replaced. */
  sessionId: string | null;
  /** Null records a deliberate sign-out, which must outrank the session it replaced. */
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

/** A payload that predates identities falls back to one derived from its contents. */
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

/**
 * Servers hand out tokens with a fixed lifetime, so the expiry doubles as the issue order: a
 * renewal that was started before another one carries the earlier expiry.
 */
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

/** Keeps the token pair that was issued last, because a stale pair may already be revoked. */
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

/** Total order on two profiles, so tabs that race cannot keep trading them. */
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

/**
 * Identity for a payload written before sessions were identified. Derived from the contents so
 * that two tabs restoring the same legacy payload agree on which session they are looking at.
 */
function legacySessionId(session: AuthSessionResponse): string {
  return `legacy-${hash(`${session.user.id}\n${session.refreshToken}`)}`;
}

function newSessionId(): string {
  return (
    globalThis.crypto?.randomUUID?.() ??
    `local-${Date.now().toString(36)}-${Math.random().toString(36).slice(2, 10)}`
  );
}

/**
 * The one place that knows whether the visitor is signed in, and the only writer of the persisted
 * session. Every tab shares `sharpnote.session`; changes are exchanged through `storage` events and
 * ordered by a revision counter, so a tab never reverts to a token or a profile that another tab
 * has already replaced.
 */
@Service()
export class TokenStorage {
  private readonly state = signal<AuthSessionResponse | null>(null);
  private sessionId: string | null = null;
  /** Highest logical clock value this tab has seen or written. */
  private revision = 0;
  /** Bumped whenever the session identity is replaced, so callers can drop results that outlived it. */
  private generation = 0;
  /** True while this tab's in-memory state is also what storage holds. */
  private stored = true;

  readonly user = computed<UserProfileResponse | null>(() => this.state()?.user ?? null);
  readonly isAuthenticated = computed(() => this.state() !== null);
  readonly accessToken = computed(() => this.state()?.accessToken ?? null);
  readonly refreshToken = computed(() => this.state()?.refreshToken ?? null);

  constructor() {
    const destroyed = inject(DestroyRef);

    this.restore();

    if (typeof window === 'undefined') {
      return;
    }

    const onStorage = (event: StorageEvent): void => this.receive(event);

    window.addEventListener('storage', onStorage);
    destroyed.onDestroy(() => window.removeEventListener('storage', onStorage));
  }

  /**
   * Snapshot of the session counter: unchanged by a renewal or a profile update, incremented by a
   * login, a sign-out, or a session that another tab signed in or out.
   */
  sessionGeneration(): number {
    return this.generation;
  }

  /** Starts a session: a login or registration. Never a renewal. */
  save(session: AuthSessionResponse): void {
    const held = this.state();
    // A caller that renews through `save` still describes the session it already holds; only a
    // different refresh token means a different session (the server issues a new one per login).
    const own =
      this.sessionId !== null && held !== null && held.refreshToken === session.refreshToken;

    if (own && sameSession(held, session)) {
      return;
    }

    this.commit(session, own ? this.sessionId : newSessionId());
  }

  /**
   * Commits a renewal of the session that is still current. Returns the session now stored, which
   * is not necessarily the one passed in: a result that arrives after another tab replaced the
   * session, or after a newer renewal, is dropped in favour of what this tab holds.
   */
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

  /**
   * Merges a profile into the current session. The tokens are always the ones this tab holds, so a
   * profile that was fetched before a renewal cannot put the old tokens back.
   */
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

  /**
   * Re-reads what the other tabs did. Call it before committing a result that was computed from an
   * older read, so a renewal or a sign-out made elsewhere is not overwritten by a late answer.
   */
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
      // This tab could not write, so storage still holds the payload it superseded: taking it
      // back would undo a sign-in or a sign-out here, and publishing again would only bump the
      // clock, so wait for the next commit to try storage.
      return;
    }

    if (persisted.revision === 0 && this.revision > 0) {
      // Written before payloads carried a clock (an older build, or a hand-written payload): it
      // cannot be ordered, so take it as the newest state and upgrade it in place.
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

      // Two tabs wrote from the same starting point and neither order is the true one: keep the
      // tokens that were issued last, agree on a profile, and publish the merge so both tabs end up
      // on the same session.
      const held = this.state();

      if (held !== null && persisted.session !== null) {
        this.commit(mergeWrites(held, persisted.session), this.sessionId);
        return;
      }
    }

    this.adopt(persisted);
  }

  /**
   * Runs `action` while holding a lock that spans every tab, re-reading storage first so the action
   * sees what the tab that held the lock before it committed. Where the Web Locks API is missing
   * (older browsers, insecure contexts) the action runs here and now, and tabs renew on their own.
   * The lock is not reentrant: an action must not call this again.
   */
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

  private restore(): void {
    const persisted = this.read();

    if (persisted === 'unavailable') {
      // Storage is disabled or blocked: the session lives in memory only.
      this.stored = false;
      return;
    }

    if (persisted === null) {
      return;
    }

    this.revision = persisted.revision;
    this.sessionId = persisted.sessionId;
    this.state.set(persisted.session);

    if (persisted.session !== null && expired(persisted.session.refreshTokenExpiresAtUtc)) {
      // A session whose refresh token is already dead is not a session; record the sign-out so the
      // other tabs stop presenting it too.
      this.clear();
    }
  }

  private commit(session: AuthSessionResponse | null, sessionId: string | null): void {
    const replaced = sessionId !== this.sessionId;

    this.sessionId = sessionId;
    this.state.set(session);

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
    // A key identifies a write, and no key identifies a cleared area: `localStorage.clear()`
    // reports `key: null`, which is a sign-out for every tab.
    if (event.key !== null && event.key !== STORAGE_KEY) {
      return;
    }

    if (!this.isSharedStorage(event)) {
      return;
    }

    // The payload is re-read instead of trusted: by the time the event is handled, a later write
    // from another tab (or from this one) may already have superseded what it describes.
    this.syncFromStorage();
  }

  /** Writes to sessionStorage raise the same event, but they are not shared between tabs. */
  private isSharedStorage(event: StorageEvent): boolean {
    try {
      return event.storageArea === null || event.storageArea === localStorage;
    } catch {
      // Reading `localStorage` itself throws when the browser has storage blocked.
      return false;
    }
  }

  private adopt(persisted: PersistedSession): void {
    const replaced = persisted.sessionId !== this.sessionId;

    this.sessionId = persisted.sessionId;
    this.state.set(persisted.session);
    this.revision = persisted.revision;
    this.stored = true;

    if (replaced) {
      this.generation += 1;
    }
  }

  /** Storage lost the payload, either because it was cleared or because it was never writable. */
  private adoptCleared(): void {
    if (!this.stored) {
      return;
    }

    // Nothing is stored anywhere, so the clock starts over with whichever tab writes next; keeping
    // a revision from before the wipe would let this tab outvote every write that follows it.
    this.revision = 0;

    if (this.sessionId === null && this.state() === null) {
      return;
    }

    this.sessionId = null;
    this.state.set(null);
    this.generation += 1;
  }

  /** This tab holds a newer state than storage does: publish it again so the other tab catches up. */
  private recover(persisted: PersistedSession): void {
    const held = this.state();

    if (held !== null && persisted.session !== null && persisted.sessionId === this.sessionId) {
      // Only the tokens are taken from the loser: a renewal may be newer than the clock says, and
      // an older pair must never come back, since the server has already rotated it away.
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
