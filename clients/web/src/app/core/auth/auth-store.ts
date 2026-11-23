import { inject, Service } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import type { LoginRequest, RegisterRequest } from '../api';
import { AuthApi } from './auth-api';
import { SessionRefresher } from './session-refresher';
import { TokenStorage } from './token-storage';

@Service()
export class AuthStore {
  private readonly api = inject(AuthApi);
  private readonly refresher = inject(SessionRefresher);
  private readonly tokens = inject(TokenStorage);

  readonly user = this.tokens.user;
  readonly isAuthenticated = this.tokens.isAuthenticated;

  async login(request: LoginRequest): Promise<void> {
    this.tokens.save(await firstValueFrom(this.api.login(request)));
  }

  async register(request: RegisterRequest): Promise<void> {
    this.tokens.save(await firstValueFrom(this.api.register(request)));
  }

  async refreshProfile(): Promise<void> {
    // What this tab holds may already be behind the other tabs: read them before asking about a
    // session that may no longer be the one they have.
    this.tokens.syncFromStorage();

    if (!this.tokens.isAuthenticated()) {
      return;
    }

    const generation = this.tokens.sessionGeneration();

    try {
      const profile = await firstValueFrom(this.api.me());

      // The answer can arrive after the visitor signed in as somebody else, or out, in this tab or
      // in another one; only a generation read after that tells which session it belongs to.
      this.tokens.syncFromStorage();

      if (this.tokens.sessionGeneration() === generation) {
        this.tokens.updateUser(profile);
      }
    } catch {
      // The interceptor has already cleared a session it could not renew.
    }
  }

  /**
   * Ends the session before anything else, so no part of the UI waits on the network, and
   * returns the work that makes the server stop honouring it.
   */
  async logout(): Promise<void> {
    // Another tab may have rotated the pair already: revoke the token that is live, not the one
    // this tab last saw, which the server has already replaced.
    this.tokens.syncFromStorage();

    const generation = this.tokens.sessionGeneration();
    const refreshToken = this.tokens.refreshToken();

    this.tokens.clear();

    // A renewal already in flight may rotate the token after the clear; settling it lets the
    // refresher revoke what it obtained instead of storing it behind the visitor's back.
    await Promise.all([this.refresher.settle(generation), this.revoke(refreshToken)]);
  }

  private async revoke(refreshToken: string | null): Promise<void> {
    if (refreshToken === null) {
      return;
    }

    try {
      await firstValueFrom(this.api.logout(refreshToken));
    } catch {
      // The local session is gone either way.
    }
  }
}
