import type {
  AuthSessionResponse,
  LoginRequest,
  LogoutRequest,
  RefreshTokenRequest,
  RegisterRequest,
  UserProfileResponse,
} from '../api';
import { httpClient } from '../http/http-client';

const BASE_URL = '/api/auth';

export const authApi = {
  login(body: LoginRequest): Promise<AuthSessionResponse> {
    return httpClient.post<AuthSessionResponse>(`${BASE_URL}/login`, body);
  },

  register(body: RegisterRequest): Promise<AuthSessionResponse> {
    return httpClient.post<AuthSessionResponse>(`${BASE_URL}/register`, body);
  },

  refresh(refreshToken: string): Promise<AuthSessionResponse> {
    return httpClient.post<AuthSessionResponse>(`${BASE_URL}/refresh`, {
      refreshToken,
    } satisfies RefreshTokenRequest);
  },

  logout(refreshToken: string): Promise<void> {
    return httpClient.post<void>(`${BASE_URL}/logout`, { refreshToken } satisfies LogoutRequest);
  },

  me(): Promise<UserProfileResponse> {
    return httpClient.get<UserProfileResponse>(`${BASE_URL}/me`);
  },
};
