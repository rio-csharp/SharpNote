import { create } from 'zustand';
import type { UserProfileResponse } from '../api';

export type AuthStatus = 'initializing' | 'authenticated' | 'anonymous' | 'unavailable';

export interface AuthState {
  status: AuthStatus;
  user: UserProfileResponse | null;
  sessionId: string | null;
  error: unknown;
}

export const useAuthStore = create<AuthState>(() => ({
  status: 'anonymous',
  user: null,
  sessionId: null,
  error: null,
}));

export function useAuth(): {
  status: AuthStatus;
  user: UserProfileResponse | null;
  isAuthenticated: boolean;
  sessionId: string | null;
  error: unknown;
} {
  const status = useAuthStore((state) => state.status);
  const user = useAuthStore((state) => state.user);
  const sessionId = useAuthStore((state) => state.sessionId);
  const error = useAuthStore((state) => state.error);
  return {
    status,
    user,
    isAuthenticated: status === 'authenticated',
    sessionId,
    error,
  };
}
