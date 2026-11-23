import { HttpClient } from '@angular/common/http';
import { inject, Service } from '@angular/core';
import type { Observable } from 'rxjs';
import type {
  AuthSessionResponse,
  LoginRequest,
  LogoutRequest,
  RefreshTokenRequest,
  RegisterRequest,
  UserProfileResponse,
} from '../api';

const BASE_URL = '/api/auth';

@Service()
export class AuthApi {
  private readonly http = inject(HttpClient);

  login(body: LoginRequest): Observable<AuthSessionResponse> {
    return this.http.post<AuthSessionResponse>(`${BASE_URL}/login`, body);
  }

  register(body: RegisterRequest): Observable<AuthSessionResponse> {
    return this.http.post<AuthSessionResponse>(`${BASE_URL}/register`, body);
  }

  refresh(refreshToken: string): Observable<AuthSessionResponse> {
    return this.http.post<AuthSessionResponse>(`${BASE_URL}/refresh`, {
      refreshToken,
    } satisfies RefreshTokenRequest);
  }

  logout(refreshToken: string): Observable<void> {
    return this.http.post<void>(`${BASE_URL}/logout`, { refreshToken } satisfies LogoutRequest);
  }

  me(): Observable<UserProfileResponse> {
    return this.http.get<UserProfileResponse>(`${BASE_URL}/me`);
  }
}
