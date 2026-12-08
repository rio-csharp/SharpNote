import type { AuthSessionResponse } from '../api';
import { HttpError } from '../http/http-error';
import { authApi } from './auth-api';
import { tokenStorage } from './token-storage';

interface Renewal {
  generation: number;
  outcome: Promise<string | null>;
}

class SessionRefresherImpl {
  private renewal: Renewal | null = null;

  /**
   * Resolves to the access token the session now holds, or null when it could not be renewed.
   * Callers of one session share a single exchange; a session that replaced it never joins one.
   */
  refresh(): Promise<string | null> {
    const generation = tokenStorage.sessionGeneration();
    const running = this.renewal;

    if (running?.generation === generation) {
      return running.outcome;
    }

    const outcome = this.exchange(generation, tokenStorage.accessToken()).finally(() => {
      if (this.renewal?.outcome === outcome) {
        this.renewal = null;
      }
    });

    this.renewal = { generation, outcome };

    return outcome;
  }

  /** Resolves once the renewal `generation` started is over, never rejecting. */
  async settle(generation: number): Promise<void> {
    const running = this.renewal;

    if (running?.generation === generation) {
      await running.outcome.catch(() => undefined);
    }
  }

  resetForTest(): void {
    this.renewal = null;
  }

  private exchange(generation: number, sent: string | null): Promise<string | null> {
    return tokenStorage.withSessionLock(async () => {
      if (tokenStorage.sessionGeneration() !== generation) {
        return null;
      }

      const stored = tokenStorage.accessToken();

      if (stored !== sent && stored !== null && !tokenStorage.accessTokenNeedsRefresh()) {
        return stored;
      }

      const refreshToken = tokenStorage.refreshToken();

      if (refreshToken === null || tokenStorage.refreshTokenExpired()) {
        tokenStorage.clear();

        return null;
      }

      return this.rotate(generation, refreshToken);
    });
  }

  private async rotate(generation: number, refreshToken: string): Promise<string | null> {
    try {
      return this.commit(generation, await authApi.refresh(refreshToken));
    } catch (error) {
      if (error instanceof HttpError && error.status === 401) {
        this.end(generation, refreshToken);
      }

      return null;
    }
  }

  private commit(generation: number, session: AuthSessionResponse): string | null {
    tokenStorage.syncFromStorage();

    if (tokenStorage.sessionGeneration() !== generation) {
      this.revoke(session.refreshToken);

      return null;
    }

    const stored = tokenStorage.saveRefresh(session);

    if (stored?.refreshToken !== session.refreshToken) {
      this.revoke(session.refreshToken);
    }

    return stored?.accessToken ?? null;
  }

  private end(generation: number, refreshToken: string): void {
    tokenStorage.syncFromStorage();

    if (
      tokenStorage.sessionGeneration() === generation &&
      tokenStorage.refreshToken() === refreshToken
    ) {
      tokenStorage.clear();
    }
  }

  private revoke(refreshToken: string): void {
    void authApi.logout(refreshToken).catch(() => undefined);
  }
}

export const sessionRefresher = new SessionRefresherImpl();
