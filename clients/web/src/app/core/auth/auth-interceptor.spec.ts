import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import type { AuthSessionResponse, UserProfileResponse } from '../api';
import { authInterceptor } from './auth-interceptor';
import { TokenStorage } from './token-storage';

const USER: UserProfileResponse = {
  id: '01930000-0000-7000-8000-000000000000',
  userName: 'rio',
  email: 'rio@example.com',
  displayName: 'Rio',
  createdAtUtc: '2026-11-22T00:00:00+00:00',
};

const STALE = '2020-01-01T00:00:00+00:00';
const LATER = '2099-01-01T00:00:00+00:00';

const EXPIRED: AuthSessionResponse = {
  user: USER,
  accessToken: 'expired',
  accessTokenExpiresAtUtc: STALE,
  refreshToken: 'refresh',
  refreshTokenExpiresAtUtc: LATER,
};

const FRESH: AuthSessionResponse = {
  ...EXPIRED,
  accessToken: 'fresh',
  accessTokenExpiresAtUtc: LATER,
};

/** What signing in as somebody else leaves behind. */
const OTHER: AuthSessionResponse = {
  ...FRESH,
  user: { ...USER, id: '01930000-0000-7000-8000-000000000001', userName: 'ada' },
  accessToken: 'other',
  refreshToken: 'other-refresh',
};

@Component({ selector: 'app-stub-page', template: '' })
class StubPage {}

describe('authInterceptor', () => {
  let testing: HttpTestingController;
  let router: Router;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideRouter([
          { path: '', pathMatch: 'full', data: { public: true }, component: StubPage },
          { path: 'notes', component: StubPage },
          { path: 'login', component: StubPage },
        ]),
        provideHttpClient(withInterceptors([authInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    testing = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
  });

  afterEach(() => testing.verify());

  it('attaches the access token to api requests only', async () => {
    store(FRESH);
    const http = TestBed.inject(HttpClient);
    const apiCall = firstValueFrom(http.get('/api/auth/me'));
    const assetCall = firstValueFrom(http.get('/logo.svg'));

    const apiRequest = testing.expectOne('/api/auth/me');
    expect(apiRequest.request.headers.get('Authorization')).toBe('Bearer fresh');
    apiRequest.flush(USER);

    const assetRequest = testing.expectOne('/logo.svg');
    expect(assetRequest.request.headers.has('Authorization')).toBe(false);
    assetRequest.flush('');

    await Promise.all([apiCall, assetCall]);
  });

  it('renews an already expired access token before sending', async () => {
    store(EXPIRED);
    const call = firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me'));

    (await nextRequest(testing, '/api/auth/refresh')).flush({ ...EXPIRED, accessToken: 'renewed' });

    const request = await nextRequest(testing, '/api/auth/me');
    expect(request.request.headers.get('Authorization')).toBe('Bearer renewed');
    request.flush(USER);

    await expect(call).resolves.toEqual(USER);
  });

  it('refreshes once and replays the failed request', async () => {
    store(FRESH);
    const call = firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me'));

    testing.expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });

    const refresh = await nextRequest(testing, '/api/auth/refresh');
    expect(refresh.request.body).toEqual({ refreshToken: 'refresh' });
    refresh.flush({ ...FRESH, accessToken: 'renewed' });

    const replay = await nextRequest(testing, '/api/auth/me');
    expect(replay.request.headers.get('Authorization')).toBe('Bearer renewed');
    replay.flush(USER);

    await expect(call).resolves.toEqual(USER);
  });

  it('does not refresh again when the replay is rejected too', async () => {
    store(FRESH);
    const call = firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me'));

    testing.expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    (await nextRequest(testing, '/api/auth/refresh')).flush({ ...FRESH, accessToken: 'renewed' });

    const replay = await nextRequest(testing, '/api/auth/me');
    replay.flush(null, { status: 401, statusText: 'Unauthorized' });

    await expect(call).rejects.toBeTruthy();
    expect(testing.match('/api/auth/refresh')).toHaveLength(0);
  });

  it('sends the visitor to the login page when renewal fails on a protected page', async () => {
    await router.navigateByUrl('/notes');
    store(FRESH);

    const call = firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me'));
    testing.expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    (await nextRequest(testing, '/api/auth/refresh')).flush(null, {
      status: 401,
      statusText: 'Unauthorized',
    });

    await expect(call).rejects.toBeTruthy();
    await settle();

    expect(router.url).toContain('/login');
    expect(TestBed.inject(TokenStorage).isAuthenticated()).toBe(false);
  });

  it('leaves a visitor on a public page when renewal fails', async () => {
    await router.navigateByUrl('/');
    store(FRESH);

    const call = firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me'));
    testing.expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    (await nextRequest(testing, '/api/auth/refresh')).flush(null, {
      status: 401,
      statusText: 'Unauthorized',
    });

    await expect(call).rejects.toBeTruthy();
    await settle();

    expect(router.url).toBe('/');
  });

  it('keeps the visitor signed in when renewal fails without rejecting the token', async () => {
    await router.navigateByUrl('/notes');
    store(FRESH);

    const call = firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me'));
    testing.expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    (await nextRequest(testing, '/api/auth/refresh')).flush(null, {
      status: 503,
      statusText: 'Service Unavailable',
    });

    await expect(call).rejects.toBeTruthy();
    await settle();

    // A server having a bad minute is not a sign-out: stay put, ready for the next attempt.
    expect(TestBed.inject(TokenStorage).isAuthenticated()).toBe(true);
    expect(router.url).toBe('/notes');
  });

  it('sends nothing when the renewal made before sending answered for another session', async () => {
    store(EXPIRED);
    const call = refusal(firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me')));

    const refresh = await nextRequest(testing, '/api/auth/refresh');

    // Signed in as somebody else while the renewal was in flight.
    store(OTHER);
    refresh.flush({ ...EXPIRED, accessToken: 'renewed', refreshToken: 'rotated' });
    await settle();

    expect(testing.match('/api/auth/me')).toHaveLength(0);
    await expect(call).resolves.toBe('rejected');
    expect(TestBed.inject(TokenStorage).accessToken()).toBe('other');

    const revoke = await nextRequest(testing, '/api/auth/logout');
    expect(revoke.request.body).toEqual({ refreshToken: 'rotated' });
    // Cleaning up the rotation is anonymous work: no token of either session rides along.
    expect(revoke.request.headers.has('Authorization')).toBe(false);
    revoke.flush(null);
  });

  it('sends nothing when the renewal made before sending ended the session', async () => {
    await router.navigateByUrl('/notes');
    store(EXPIRED);

    const call = refusal(firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me')));
    (await nextRequest(testing, '/api/auth/refresh')).flush(null, {
      status: 401,
      statusText: 'Unauthorized',
    });
    await settle();

    expect(testing.match('/api/auth/me')).toHaveLength(0);
    await expect(call).resolves.toBe('rejected');
    await settle();

    expect(router.url).toContain('/login');
  });

  it('renews once per request when the renewal made before sending fails', async () => {
    await router.navigateByUrl('/notes');
    store(EXPIRED);
    const call = refusal(firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me')));

    (await nextRequest(testing, '/api/auth/refresh')).flush(null, {
      status: 503,
      statusText: 'Service Unavailable',
    });

    // The token may still be good for a moment, so the request goes out with it and only 401s.
    const request = await nextRequest(testing, '/api/auth/me');
    expect(request.request.headers.get('Authorization')).toBe('Bearer expired');
    request.flush(null, { status: 401, statusText: 'Unauthorized' });
    await settle();

    // One exchange per request: the failure that is not a rejection must not be retried here.
    expect(testing.match('/api/auth/refresh')).toHaveLength(0);
    await expect(call).resolves.toBe('rejected');
    await settle();

    expect(TestBed.inject(TokenStorage).isAuthenticated()).toBe(true);
    expect(TestBed.inject(TokenStorage).accessToken()).toBe('expired');
    expect(router.url).toBe('/notes');
  });

  it('sends the session endpoints without a token and without renewing', async () => {
    // A session whose access token is due for renewal is exactly the one a login or a cleanup
    // must not drag along with it.
    store(EXPIRED);
    const http = TestBed.inject(HttpClient);
    const urls = ['/api/auth/login', '/api/auth/register', '/api/auth/refresh', '/api/auth/logout'];
    const calls = urls.map((url) => firstValueFrom(http.post(url, {})));

    for (const url of urls) {
      const request = testing.expectOne(url);
      expect(request.request.headers.has('Authorization')).toBe(false);
      request.flush(null);
    }

    await Promise.all(calls);
    expect(testing.match('/api/auth/refresh')).toHaveLength(0);
  });

  it('does not renew a session while revoking it', async () => {
    store(EXPIRED);
    const call = firstValueFrom(
      TestBed.inject(HttpClient).post('/api/auth/logout', { refreshToken: 'refresh' }),
    );

    const revoke = testing.expectOne('/api/auth/logout');
    expect(revoke.request.headers.has('Authorization')).toBe(false);
    revoke.flush(null, { status: 401, statusText: 'Unauthorized' });

    await expect(call).rejects.toBeTruthy();
    // A rejected cleanup must not renew the session it was cleaning up after.
    expect(testing.match('/api/auth/refresh')).toHaveLength(0);
    expect(TestBed.inject(TokenStorage).isAuthenticated()).toBe(true);
  });

  it('does not replay a failed request for the session that replaced it', async () => {
    store(FRESH);
    const call = firstValueFrom(TestBed.inject(HttpClient).get('/api/auth/me'));

    testing.expectOne('/api/auth/me').flush(null, { status: 401, statusText: 'Unauthorized' });
    const refresh = await nextRequest(testing, '/api/auth/refresh');

    // Signed in as somebody else while the renewal was in flight.
    store(OTHER);
    refresh.flush({ ...FRESH, accessToken: 'renewed', refreshToken: 'rotated' });

    await expect(call).rejects.toBeTruthy();
    expect(testing.match('/api/auth/me')).toHaveLength(0);
    expect(TestBed.inject(TokenStorage).accessToken()).toBe('other');

    const revoke = await nextRequest(testing, '/api/auth/logout');
    expect(revoke.request.body).toEqual({ refreshToken: 'rotated' });
    revoke.flush(null);
  });
});

function store(session: AuthSessionResponse): void {
  TestBed.inject(TokenStorage).save(session);
}

/** Settles with whether the call was refused, so an awaited refusal is never left unhandled. */
function refusal(call: Promise<unknown>): Promise<string> {
  return call.then(
    () => 'resolved',
    () => 'rejected',
  );
}

async function settle(): Promise<void> {
  for (let tick = 0; tick < 5; tick += 1) {
    await new Promise((resolve) => setTimeout(resolve, 0));
  }
}

async function nextRequest(testing: HttpTestingController, url: string) {
  for (let attempt = 0; attempt < 20; attempt += 1) {
    const matches = testing.match(url);

    if (matches.length > 0) {
      return matches[0]!;
    }

    await new Promise((resolve) => setTimeout(resolve, 0));
  }

  throw new Error(`Nothing was sent to ${url}.`);
}
