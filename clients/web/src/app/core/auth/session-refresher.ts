import { HttpErrorResponse } from '@angular/common/http';
import { inject, Service } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { AuthSessionResponse } from '../api';
import { AuthApi } from './auth-api';
import { TokenStorage } from './token-storage';

/** A renewal in flight, tagged with the session that asked for it. */
interface Renewal {
  generation: number;
  outcome: Promise<string | null>;
}

@Service()
export class SessionRefresher {
  private readonly api = inject(AuthApi);
  private readonly tokens = inject(TokenStorage);
  private renewal: Renewal | null = null;

  /**
   * Resolves to the access token the session now holds, or null when it could not be renewed.
   * Callers of one session share a single exchange; a session that replaced it never joins one.
   */
  refresh(): Promise<string | null> {
    const generation = this.tokens.sessionGeneration();
    const running = this.renewal;

    if (running?.generation === generation) {
      return running.outcome;
    }

    const outcome = this.exchange(generation, this.tokens.accessToken()).finally(() => {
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

  private exchange(generation: number, sent: string | null): Promise<string | null> {
    // The lock re-reads storage before it hands over, so the check below sees what the tab that
    // went first committed.
    return this.tokens.withSessionLock(async () => {
      if (this.tokens.sessionGeneration() !== generation) {
        // The visitor moved to another session before the lock was granted: this one is over, and
        // its caller must not send anything with the token of the session that replaced it.
        return null;
      }

      const stored = this.tokens.accessToken();

      if (stored !== sent && stored !== null && !this.tokens.accessTokenNeedsRefresh()) {
        // Another tab rotated the pair while this one queued: spend no request of our own.
        return stored;
      }

      const refreshToken = this.tokens.refreshToken();

      if (refreshToken === null || this.tokens.refreshTokenExpired()) {
        this.tokens.clear();

        return null;
      }

      return this.rotate(generation, refreshToken);
    });
  }

  private async rotate(generation: number, refreshToken: string): Promise<string | null> {
    try {
      return this.commit(generation, await firstValueFrom(this.api.refresh(refreshToken)));
    } catch (error) {
      // Only the server saying the token is invalid ends the session. A transport fault, or a
      // server that is briefly unwell, must leave it in place so the next attempt can work.
      if (error instanceof HttpErrorResponse && error.status === 401) {
        this.end(generation, refreshToken);
      }

      return null;
    }
  }

  private commit(generation: number, session: AuthSessionResponse): string | null {
    // The visitor may have signed in again, or out, while the server was rotating the pair.
    this.tokens.syncFromStorage();

    if (this.tokens.sessionGeneration() !== generation) {
      // The rotation belongs to a session that no longer exists: neither keep it, nor leave it
      // usable on the server, nor hand it back to a caller that would send it for somebody else.
      this.revoke(session.refreshToken);

      return null;
    }

    const stored = this.tokens.saveRefresh(session);

    if (stored?.refreshToken !== session.refreshToken) {
      // A rotation nobody can store must neither be kept nor stay usable on the server.
      this.revoke(session.refreshToken);
    }

    return stored?.accessToken ?? null;
  }

  private end(generation: number, refreshToken: string): void {
    this.tokens.syncFromStorage();

    if (
      this.tokens.sessionGeneration() === generation &&
      this.tokens.refreshToken() === refreshToken
    ) {
      this.tokens.clear();
    }
  }

  private revoke(refreshToken: string): void {
    void firstValueFrom(this.api.logout(refreshToken)).catch(() => undefined);
  }
}
