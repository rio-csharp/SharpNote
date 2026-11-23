import { TestBed } from '@angular/core/testing';
import { Router, UrlTree, provideRouter } from '@angular/router';
import type { AuthSessionResponse } from '../api';
import { guestGuard } from './guest-guard';
import { TokenStorage } from './token-storage';

const SESSION: AuthSessionResponse = {
  user: {
    id: '01930000-0000-7000-8000-000000000000',
    userName: 'rio',
    email: 'rio@example.com',
    displayName: 'Rio',
    createdAtUtc: '2026-11-22T00:00:00+00:00',
  },
  accessToken: 'access',
  accessTokenExpiresAtUtc: '2099-01-01T00:15:00+00:00',
  refreshToken: 'refresh',
  refreshTokenExpiresAtUtc: '2099-12-22T00:00:00+00:00',
};

function runGuard(): unknown {
  return TestBed.runInInjectionContext(() => guestGuard({} as never, { url: '/login' } as never));
}

describe('guestGuard', () => {
  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
  });

  it('lets a signed-out visitor reach the guest pages', () => {
    expect(runGuard()).toBe(true);
  });

  it('sends a signed-in visitor home', () => {
    TestBed.inject(TokenStorage).save(SESSION);

    const result = runGuard();

    expect(result instanceof UrlTree).toBe(true);
    expect(TestBed.inject(Router).serializeUrl(result as UrlTree)).toBe('/');
  });
});
