import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { Component } from '@angular/core';
import type { ComponentFixture } from '@angular/core/testing';
import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import type { AuthSessionResponse } from '@core/api';
import { Translator } from '@core/i18n/translator';
import { App } from './app';

const SESSION: AuthSessionResponse = {
  user: {
    id: '01930000-0000-7000-8000-000000000000',
    userName: 'rio',
    email: 'rio@example.com',
    displayName: 'Rio',
    createdAtUtc: '2026-11-22T00:00:00+00:00',
  },
  accessToken: 'access',
  accessTokenExpiresAtUtc: '2099-11-22T00:15:00+00:00',
  refreshToken: 'refresh',
  refreshTokenExpiresAtUtc: '2099-12-22T00:00:00+00:00',
};

@Component({ selector: 'app-stub-page', template: '' })
class StubPage {}

beforeEach(() => localStorage.clear());

it('renders the brand', async () => {
  TestBed.configureTestingModule({
    imports: [App],
    providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
  });

  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();

  expect((fixture.nativeElement as HTMLElement).textContent).toContain('SharpNote');
});

it('sends the visitor to the sign-in page with the page they are on', async () => {
  TestBed.configureTestingModule({
    imports: [App],
    providers: [
      provideRouter([
        { path: 'notes', component: StubPage },
        { path: 'login', data: { public: true }, component: StubPage },
      ]),
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });

  const router = TestBed.inject(Router);
  await router.navigateByUrl('/notes');

  const fixture = TestBed.createComponent(App);
  await fixture.whenStable();

  const link = signIn(fixture);
  expect(link.getAttribute('href')).toBe('/login?returnUrl=%2Fnotes');
});

it('keeps sign out in the account menu until the visitor opens it', async () => {
  localStorage.setItem('sharpnote.session', JSON.stringify(SESSION));
  TestBed.configureTestingModule({
    imports: [App],
    providers: [
      provideRouter([{ path: 'notes', component: StubPage }]),
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });

  const router = TestBed.inject(Router);
  const testing = TestBed.inject(HttpTestingController);

  await router.navigateByUrl('/notes');

  const fixture = TestBed.createComponent(App);
  const profile = await nextRequest(testing, '/api/auth/me');
  profile.flush(SESSION.user);
  await settle();
  fixture.detectChanges();

  const element = fixture.nativeElement as HTMLElement;
  const menu = () => element.querySelector('[role="menu"]');

  expect(menu()).toBeNull();

  openAccountMenu(fixture);
  expect(menu()?.textContent).toContain(TestBed.inject(Translator).t('header.signOut'));
});

it('leaves a protected page without waiting for the server to revoke the session', async () => {
  localStorage.setItem('sharpnote.session', JSON.stringify(SESSION));
  TestBed.configureTestingModule({
    imports: [App],
    providers: [
      provideRouter([
        { path: 'notes', component: StubPage },
        { path: 'login', data: { public: true }, component: StubPage },
      ]),
      provideHttpClient(),
      provideHttpClientTesting(),
    ],
  });

  const router = TestBed.inject(Router);
  const testing = TestBed.inject(HttpTestingController);

  await router.navigateByUrl('/notes');

  const fixture = TestBed.createComponent(App);
  const profile = await nextRequest(testing, '/api/auth/me');
  profile.flush(SESSION.user);
  await settle();
  fixture.detectChanges();

  openAccountMenu(fixture);
  signOut(fixture).click();
  await settle();

  expect(router.url).toContain('/login');

  // The revocation is still on the wire, and the visitor is already on the login page.
  testing.expectOne('/api/auth/logout').flush(null);
});

function signIn(fixture: ComponentFixture<App>): HTMLAnchorElement {
  const label = TestBed.inject(Translator).t('header.signIn');
  const links = (fixture.nativeElement as HTMLElement).querySelectorAll('a');
  const link = [...links].find((candidate) => candidate.textContent?.trim() === label);

  if (!(link instanceof HTMLAnchorElement)) {
    throw new Error(`The "${label}" link is missing.`);
  }

  return link;
}

function openAccountMenu(fixture: ComponentFixture<App>): void {
  const trigger = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')].find(
    (candidate) => candidate.getAttribute('aria-haspopup') === 'menu',
  );

  if (!(trigger instanceof HTMLButtonElement)) {
    throw new Error('The account menu trigger is missing.');
  }

  trigger.click();
  fixture.detectChanges();
}

function signOut(fixture: ComponentFixture<App>): HTMLButtonElement {
  const label = TestBed.inject(Translator).t('header.signOut');
  const buttons = (fixture.nativeElement as HTMLElement).querySelectorAll('button');
  const button = [...buttons].find((candidate) => candidate.textContent?.trim() === label);

  if (!(button instanceof HTMLButtonElement)) {
    throw new Error(`The "${label}" button is missing.`);
  }

  return button;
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
