import type { LoginRequest, RegisterRequest, UserProfileResponse } from '../api';
import { authApi } from './auth-api';
import { sessionRefresher } from './session-refresher';
import { tokenStorage, useTokenStore } from './token-storage';

async function revoke(refreshToken: string | null): Promise<void> {
  if (refreshToken === null) {
    return;
  }

  try {
    await authApi.logout(refreshToken);
  } catch {
    // The local session is gone either way.
  }
}

export const authStore = {
  async login(request: LoginRequest): Promise<void> {
    tokenStorage.save(await authApi.login(request));
  },

  async register(request: RegisterRequest): Promise<void> {
    tokenStorage.save(await authApi.register(request));
  },

  async refreshProfile(): Promise<void> {
    tokenStorage.syncFromStorage();

    if (!tokenStorage.isAuthenticated()) {
      return;
    }

    const generation = tokenStorage.sessionGeneration();

    try {
      const profile = await authApi.me();

      tokenStorage.syncFromStorage();

      if (tokenStorage.sessionGeneration() === generation) {
        tokenStorage.updateUser(profile);
      }
    } catch {
      // The client has already cleared a session it could not renew.
    }
  },

  async logout(): Promise<void> {
    tokenStorage.syncFromStorage();

    const generation = tokenStorage.sessionGeneration();
    const refreshToken = tokenStorage.refreshToken();

    tokenStorage.clear();

    await Promise.all([sessionRefresher.settle(generation), revoke(refreshToken)]);
  },
};

export function useAuth(): {
  user: UserProfileResponse | null;
  isAuthenticated: boolean;
} {
  const session = useTokenStore((state) => state.session);
  return {
    user: session?.user ?? null,
    isAuthenticated: session !== null,
  };
}
