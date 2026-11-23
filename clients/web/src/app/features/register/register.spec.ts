import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import type { ComponentFixture } from '@angular/core/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { TokenStorage } from '@core/auth/token-storage';
import { Register } from './register';

describe('Register', () => {
  let testing: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      imports: [Register],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    testing = TestBed.inject(HttpTestingController);
  });

  afterEach(() => testing.verify());

  it('shows the field error on the label line instead of under the input', async () => {
    const fixture = TestBed.createComponent(Register);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    element.querySelector('form')?.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    const error = element.querySelector('#email-error');
    expect(error?.textContent).toContain('Enter your email');
    expect(error?.parentElement?.querySelector('label')?.getAttribute('for')).toBe('email');
    expect(error?.closest('div.flex-col')?.querySelector('input')).not.toBeNull();
  });

  it('translates the conflict code the api answers with', async () => {
    const fixture = TestBed.createComponent(Register);
    await fixture.whenStable();
    const element = fixture.nativeElement as HTMLElement;

    typeInto(element, '#email', 'rio@example.com');
    typeInto(element, '#userName', 'rio');
    typeInto(element, '#displayName', 'Rio');
    typeInto(element, '#password', 'secret123');
    element.querySelector('form')?.dispatchEvent(new Event('submit'));
    await fixture.whenStable();

    testing
      .expectOne('/api/auth/register')
      .flush(
        { code: 'email_already_registered', detail: 'This email address is already registered.' },
        { status: 409, statusText: 'Conflict' },
      );
    await settle(fixture);

    expect(element.textContent).toContain('That email is already registered.');
    expect(TestBed.inject(TokenStorage).isAuthenticated()).toBe(false);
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
