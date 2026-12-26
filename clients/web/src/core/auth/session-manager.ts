import type { AuthSessionResponse, LoginRequest, RegisterRequest } from '@core/api';
import { clearUserDrafts } from '../drafts/draft-storage';
import { clearAllPageCache, clearUserPageCache } from '../pages/page-cache';
import { configureAuthTransport } from '../http/http-client';
import { HttpError } from '../http/http-error';
import { authApi } from './auth-api';
import { useAuthStore } from './auth-store';
import {
  isRecordExpired,
  sameStoredRecord,
  sessionStorage,
  type StoredSessionRecord,
} from './session-storage';

const LOCK_NAME = 'sharpnote.session';
const ACCESS_TOKEN_SKEW_MS = 30_000;

function hasWebLocks(): boolean {
  try {
    return typeof globalThis.navigator?.locks?.request === 'function';
  } catch {
    return false;
  }
}

function toStoredRecord(session: AuthSessionResponse): StoredSessionRecord {
  return {
    sessionId: session.sessionId,
    refreshToken: session.refreshToken,
    refreshTokenExpiresAtUtc: session.refreshTokenExpiresAtUtc,
  };
}

function isConfirmedInvalidRefresh(error: unknown): boolean {
  if (!(error instanceof HttpError) || error.status !== 401) {
    return false;
  }

  const body = error.body as { code?: unknown } | null;
  return body?.code === 'invalid_refresh_token';
}

class SessionManager {
  private sessionId: string | null = null;
  private accessToken: string | null = null;
  private accessTokenExpiresAtUtc: string | null = null;

  private generation = 0;
  private pendingRefresh: Promise<string | null> | null = null;
  private unsubscribeStorage?: () => void;

  constructor() {
    this.init();
  }

  private init(): void {
    this.unsubscribeStorage?.();
    this.unsubscribeStorage = sessionStorage.subscribe(() => this.reconcileFromStorage());
    this.setIdentity(this.readSessionId());
    configureAuthTransport({
      prepareRequest: () => {
        if (this.sessionId) this.reconcileFromStorage();
        return this.accessToken;
      },
      getGeneration: () => this.generation,
      hasRefreshSession: () => this.sessionId !== null,
      needsRefresh: () => this.accessTokenNeedsRefresh(),
      getStatus: () => useAuthStore.getState().status,
      refresh: (rejected) => this.refresh(rejected),
    });
  }

  sessionGeneration(): number {
    return this.generation;
  }

  currentSessionId(): string | null {
    return this.sessionId;
  }

  accessTokenNeedsRefresh(): boolean {
    if (this.accessToken === null || this.accessTokenExpiresAtUtc === null) {
      return true;
    }

    const expiresAt = Date.parse(this.accessTokenExpiresAtUtc);
    return Number.isNaN(expiresAt) || expiresAt - ACCESS_TOKEN_SKEW_MS <= Date.now();
  }

  private readSessionId(): string | null | undefined {
    if (!hasWebLocks()) return undefined;
    const result = sessionStorage.read();
    if (result.kind === 'unavailable') return undefined;
    return result.kind === 'ok' && result.record && !isRecordExpired(result.record)
      ? result.record.sessionId
      : null;
  }

  private setIdentity(id: string | null | undefined, session?: AuthSessionResponse): void {
    const previousSessionId = this.sessionId;
    const previousUserId = useAuthStore.getState().user?.id;
    if (id !== this.sessionId) {
      this.generation += 1;
      this.pendingRefresh = null;
    }

    this.sessionId = id ?? null;
    this.accessToken = session?.accessToken ?? null;
    this.accessTokenExpiresAtUtc = session?.accessTokenExpiresAtUtc ?? null;
    useAuthStore.setState({
      status:
        id === undefined
          ? 'unavailable'
          : session
            ? 'authenticated'
            : id
              ? 'initializing'
              : 'anonymous',
      user: session?.user ?? null,
      sessionId: this.sessionId,
      error: null,
    });

    if (previousSessionId !== null && id === null) {
      void (previousUserId ? clearUserPageCache(previousUserId) : clearAllPageCache()).catch(
        () => undefined,
      );
    }
  }

  private async withLock<T>(
    action: (record: StoredSessionRecord | null) => T,
    checkWrite = false,
  ): Promise<Awaited<T> | null> {
    let acquired = false;
    try {
      return await navigator.locks.request(LOCK_NAME, () => {
        acquired = true;
        const current = sessionStorage.read();
        if (current.kind === 'unavailable' || (checkWrite && !sessionStorage.canWrite())) {
          this.setIdentity(undefined);
          return null;
        }
        if (current.kind === 'malformed' || (current.record && isRecordExpired(current.record))) {
          if (!sessionStorage.clear()) {
            this.setIdentity(undefined);
            return null;
          }
          void clearAllPageCache().catch(() => undefined);
          return action(null);
        }
        return action(current.record);
      });
    } catch (error) {
      if (acquired) throw error;
      this.setIdentity(undefined);
      return null;
    }
  }

  private stillCurrent(record: StoredSessionRecord, expected: number): boolean {
    if (this.generation !== expected) return false;
    const current = sessionStorage.read();
    if (current.kind === 'unavailable') this.setIdentity(undefined);
    return current.kind === 'ok' && sameStoredRecord(current.record, record);
  }

  reconcileFromStorage(): void {
    if (useAuthStore.getState().status === 'unavailable') return;
    const nextId = this.readSessionId();
    if (this.sessionId === nextId) return;
    this.setIdentity(nextId);
    if (nextId) void this.refresh();
  }

  async restore(): Promise<void> {
    await this.withLock((record) => {
      const id = record?.sessionId ?? null;
      if (this.sessionId !== id || useAuthStore.getState().status === 'unavailable') {
        this.setIdentity(id);
      }
    }, true);

    if (this.sessionId && (!this.accessToken || useAuthStore.getState().error)) {
      await this.refresh(this.accessToken);
    }
  }

  login(request: LoginRequest): Promise<boolean> {
    return this.startSession(() => authApi.login(request));
  }

  register(request: RegisterRequest): Promise<boolean> {
    return this.startSession(() => authApi.register(request));
  }

  private async startSession(issue: () => Promise<AuthSessionResponse>): Promise<boolean> {
    if (useAuthStore.getState().status === 'unavailable') return false;
    const expectedGeneration = this.generation;
    const expectedSessionId = this.sessionId;
    const ready = await this.withLock(
      (current) => (current?.sessionId ?? null) === expectedSessionId,
      true,
    );
    if (!ready || this.generation !== expectedGeneration) {
      this.reconcileFromStorage();
      return false;
    }
    const session = await issue();

    const accepted = await this.withLock((current) => {
      if (
        expectedGeneration !== this.generation ||
        (current?.sessionId ?? null) !== expectedSessionId
      ) {
        return false;
      }

      if (!sessionStorage.replace(toStoredRecord(session))) {
        this.setIdentity(undefined);
        return false;
      }
      this.setIdentity(session.sessionId, session);
      return true;
    });

    if (!accepted) {
      void authApi.logout(session.refreshToken).catch(() => undefined);
      this.reconcileFromStorage();
    }
    return accepted === true;
  }

  refresh(rejectedAccessToken?: string | null): Promise<string | null> {
    if (!this.sessionId) return Promise.resolve(null);
    if (this.pendingRefresh) return this.pendingRefresh;

    const expected = this.generation;
    const outcome = this.withLock(async (record) => {
      if (this.generation !== expected) return null;
      if (!record) {
        this.setIdentity(null);
        return null;
      }
      if (record.sessionId !== this.sessionId) return null;

      if (
        this.accessToken &&
        !this.accessTokenNeedsRefresh() &&
        this.accessToken !== rejectedAccessToken
      ) {
        return this.accessToken;
      }
      return this.rotate(record, expected);
    }, true).finally(() => {
      if (this.pendingRefresh === outcome) {
        this.pendingRefresh = null;
        this.reconcileFromStorage();
      }
    });
    this.pendingRefresh = outcome;
    return outcome;
  }

  private async rotate(record: StoredSessionRecord, expected: number): Promise<string | null> {
    let session: AuthSessionResponse;
    try {
      session = await authApi.refresh(record.refreshToken);
    } catch (error) {
      if (this.stillCurrent(record, expected)) {
        if (isConfirmedInvalidRefresh(error)) {
          this.setIdentity(sessionStorage.clear() ? null : undefined);
        } else {
          useAuthStore.setState({ error });
        }
      }
      return null;
    }

    if (!this.stillCurrent(record, expected)) {
      void authApi.logout(session.refreshToken).catch(() => undefined);
      return null;
    }

    if (
      session.sessionId !== record.sessionId ||
      !sessionStorage.replace(toStoredRecord(session))
    ) {
      sessionStorage.clear();
      this.setIdentity(undefined);
      void authApi.logout(session.refreshToken).catch(() => undefined);
      return null;
    }

    this.setIdentity(session.sessionId, session);
    return session.accessToken;
  }

  async logout(): Promise<void> {
    const expected = this.generation;
    const userId = useAuthStore.getState().user?.id;
    const signedOut = await this.withLock(async (record) => {
      if (this.generation !== expected) return false;
      if (record && record.sessionId !== this.sessionId) return false;

      if (record) {
        await authApi.logout(record.refreshToken);
        if (!this.stillCurrent(record, expected)) {
          return false;
        }
      }
      if (this.sessionId === null) this.generation += 1;
      this.setIdentity(sessionStorage.clear() ? null : undefined);
      return true;
    });

    if (useAuthStore.getState().status === 'unavailable') {
      throw new Error('Session storage is unavailable.');
    }
    if (!signedOut) {
      this.reconcileFromStorage();
      return;
    }
    if (userId) {
      await clearUserDrafts(userId).catch(() => undefined);
      await clearUserPageCache(userId).catch(() => undefined);
    }
  }

  resetForTest(): void {
    this.pendingRefresh = null;
    this.generation += 1;
    this.init();
  }
}

export const sessionManager = new SessionManager();
