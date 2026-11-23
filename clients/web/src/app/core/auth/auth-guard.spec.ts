import { TestBed } from '@angular/core/testing';
import {
  Router,
  type ActivatedRouteSnapshot,
  type RouterStateSnapshot,
  UrlTree,
  provideRouter,
} from '@angular/router';
import type { AuthSessionResponse } from '../api';
import { authGuard } from './auth-guard';
import { TokenStorage } from './token-storage';

const snapshot = { url: '/' } as RouterStateSnapshot;
const route = {} as ActivatedRouteSnapshot;

function runGuard(): unknown {
  return TestBed.runInInjectionContext(() => authGuard(route, snapshot));
}

describe('authGuard', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  it('sends anonymous visitors to the login page with the target url', () => {
    const result = runGuard();

    expect(result instanceof UrlTree).toBe(true);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/login?returnUrl=%2F');
  });

  it('lets an authenticated visitor through', () => {
    TestBed.inject(TokenStorage).save({
      user: {
        id: '01930000-0000-7000-8000-000000000000',
        userName: 'rio',
        email: 'rio@example.com',
        displayName: 'Rio',
        createdAtUtc: '2026-11-22T00:00:00+00:00',
      },
      accessToken: 'access',
      accessTokenExpiresAtUtc: '2026-11-22T00:15:00+00:00',
      refreshToken: 'refresh',
      refreshTokenExpiresAtUtc: '2026-12-22T00:00:00+00:00',
    } satisfies AuthSessionResponse);

    expect(runGuard()).toBe(true);
  });
});
