import type {
  AuthSessionResponse,
  LoginRequest,
  RegisterRequest,
  UserProfileResponse,
} from '../api';
import { clearUserDrafts } from '../drafts/draft-storage';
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

async function startSession(issue: () => Promise<AuthSessionResponse>): Promise<boolean> {
  tokenStorage.syncFromStorage();
  const generation = tokenStorage.sessionGeneration();
  const session = await issue();
  const saved = await tokenStorage.withSessionLock(() => {
    if (generation !== tokenStorage.sessionGeneration()) {
      return Promise.resolve(false);
    }
    tokenStorage.save(session);
    return Promise.resolve(true);
  });
  if (!saved) {
    void revoke(session.refreshToken);
  }
  return saved;
}

export const authStore = {
  login(request: LoginRequest): Promise<boolean> {
    return startSession(() => authApi.login(request));
  },

  register(request: RegisterRequest): Promise<boolean> {
    return startSession(() => authApi.register(request));
  },

  async refreshProfile(): Promise<void> {
    tokenStorage.syncFromStorage();

    if (!tokenStorage.isAuthenticated()) {
      return;
    }

    const generation = tokenStorage.sessionGeneration();

    try {
      if (tokenStorage.accessToken() === null) {
        await sessionRefresher.refresh();
        return;
      }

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

    const userId = tokenStorage.user()?.id;
    tokenStorage.clear();

    await Promise.all([
      sessionRefresher.settle(generation),
      revoke(refreshToken),
      userId && clearUserDrafts(userId).catch(() => undefined),
    ]);
  },
};

export function useAuth(): {
  user: UserProfileResponse | null;
  isAuthenticated: boolean;
  sessionId: string | null;
} {
  const user = useTokenStore((state) => state.user);
  const hasRefreshSession = useTokenStore((state) => state.hasRefreshSession);
  const sessionId = useTokenStore((state) => state.sessionId);
  return {
    user,
    isAuthenticated: user !== null || hasRefreshSession,
    sessionId,
  };
}
