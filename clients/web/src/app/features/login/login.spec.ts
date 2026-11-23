import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import type { ComponentFixture } from '@angular/core/testing';
import { Router, provideRouter, withComponentInputBinding } from '@angular/router';
import { RouterOutlet } from '@angular/router';
import type { AuthSessionResponse } from '@core/api';
import { TokenStorage } from '@core/auth/token-storage';
import { Login } from './login';

const SESSION: AuthSessionResponse = {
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
};

@Component({ selector: 'app-test-home', template: '' })
class TestHome {}

@Component({
  selector: 'app-test-shell',
  imports: [RouterOutlet],
  template: '<router-outlet />',
})
class TestShell {}

describe('Login', () => {
  let testing: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [Login],
      providers: [
        provideRouter([{ path: '', component: TestHome }]),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    testing = TestBed.inject(HttpTestingController);
  });

  afterEach(() => testing.verify());

  it('explains a missing password instead of calling the api', async () => {
    const fixture = TestBed.createComponent(Login);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    typeInto(element, 'input[autocomplete="username"]', 'rio');
    const password = element.querySelector<HTMLInputElement>('input[type="password"]');

    password?.dispatchEvent(new Event('blur'));
    element.querySelector('form')?.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    expect(element.textContent).toContain('Enter your password');
  });

  it('posts the credentials and stores the session', async () => {
    const fixture = TestBed.createComponent(Login);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    typeInto(element, 'input[autocomplete="username"]', 'rio');
    typeInto(element, 'input[type="password"]', 'secret123');
    element.querySelector('form')?.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    const request = testing.expectOne('/api/auth/login');
    expect(request.request.body).toEqual({ identifier: 'rio', password: 'secret123' });
    request.flush(SESSION);
    await fixture.whenStable();

    expect(TestBed.inject(TokenStorage).isAuthenticated()).toBe(true);
    expect(TestBed.inject(TokenStorage).accessToken()).toBe('access');
  });

  it('ignores a return url that would leave the app', async () => {
    const fixture = TestBed.createComponent(Login);
    fixture.componentRef.setInput('returnUrl', '//example.com/notes');
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    typeInto(element, 'input[autocomplete="username"]', 'rio');
    typeInto(element, 'input[type="password"]', 'secret123');
    element.querySelector('form')?.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    testing.expectOne('/api/auth/login').flush(SESSION);
    await settle(fixture);

    expect(TestBed.inject(Router).url).toBe('/');
  });
});

describe('Login reached through the router', () => {
  let testing: HttpTestingController;
  let router: Router;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [TestShell],
      providers: [
        provideRouter(
          [
            { path: '', component: TestHome },
            { path: 'notes', component: TestHome },
            { path: 'login', component: Login },
          ],
          withComponentInputBinding(),
        ),
        provideHttpClient(),
        provideHttpClientTesting(),
      ],
    });
    testing = TestBed.inject(HttpTestingController);
    router = TestBed.inject(Router);
    router.initialNavigation();
  });

  afterEach(() => testing.verify());

  it('returns to the home page when the url carries no return url', async () => {
    await router.navigateByUrl('/login');
    const fixture = TestBed.createComponent(TestShell);
    await fixture.whenStable();

    const element = fixture.nativeElement as HTMLElement;
    typeInto(element, 'input[autocomplete="username"]', 'rio');
    typeInto(element, 'input[type="password"]', 'secret123');
    element.querySelector('form')?.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    testing.expectOne('/api/auth/login').flush(SESSION);
    await settle(fixture);

    expect(router.url).toBe('/');
    expect(element.textContent).not.toContain('Something went wrong');
  });

  it('returns to the url it was sent from', async () => {
    await router.navigateByUrl('/login?returnUrl=%2Fnotes');
    const fixture = TestBed.createComponent(TestShell);
    await fixture.whenStable();

    const element = fixture.nativeElement as HTMLElement;
    typeInto(element, 'input[autocomplete="username"]', 'rio');
    typeInto(element, 'input[type="password"]', 'secret123');
    element.querySelector('form')?.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    testing.expectOne('/api/auth/login').flush(SESSION);
    await settle(fixture);

    expect(router.url).toBe('/notes');
  });
});

async function settle(fixture: ComponentFixture<unknown>): Promise<void> {
  for (let tick = 0; tick < 3; tick += 1) {
    await new Promise((resolve) => setTimeout(resolve, 0));
    await fixture.whenStable();
  }
}

function typeInto(element: HTMLElement, selector: string, value: string): void {
  const input = element.querySelector<HTMLInputElement>(selector);

  if (!input) {
    throw new Error(`No input matching ${selector}`);
  }

  input.value = value;
  input.dispatchEvent(new Event('input'));
}
