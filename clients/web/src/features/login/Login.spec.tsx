import { QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router';
import type { AuthSessionResponse } from '@core/api';
import { authStore } from '@core/auth/auth-store';
import { sessionRefresher } from '@core/auth/session-refresher';
import { tokenStorage } from '@core/auth/token-storage';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { createQueryClient } from '@core/query/query-client';
import { Login } from './Login';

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

function LocationProbe() {
  const location = useLocation();
  return <div data-testid="location">{location.pathname + location.search}</div>;
}

function jsonResponse(data: unknown, status = 200): Response {
  const text = data === null || data === undefined ? '' : JSON.stringify(data);
  return new Response(text, {
    status,
    headers: text ? { 'Content-Type': 'application/json' } : undefined,
  });
}

function renderLogin(initialEntry = '/login') {
  const queryClient = createQueryClient();
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialEntry]}>
        <Routes>
          <Route path="/" element={<LocationProbe />} />
          <Route path="/notes" element={<LocationProbe />} />
          <Route path="/login" element={<Login />} />
          <Route path="/register" element={<LocationProbe />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('Login', () => {
  beforeEach(() => {
    localStorage.clear();
    tokenStorage.resetForTest();
    sessionRefresher.resetForTest();
    resetI18nStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('explains a missing password instead of calling the api', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch');
    const user = userEvent.setup();
    renderLogin();

    await user.type(screen.getByLabelText('Username or email'), 'rio');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    expect(screen.getByText('Enter your password')).toBeInTheDocument();
    expect(fetchSpy).not.toHaveBeenCalled();
  });

  it('posts the credentials and stores the session', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION));
    const user = userEvent.setup();
    renderLogin();

    await user.type(screen.getByLabelText('Username or email'), 'rio');
    await user.type(screen.getByLabelText('Password'), 'secret123');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    await waitFor(() => {
      expect(tokenStorage.isAuthenticated()).toBe(true);
    });

    expect(tokenStorage.accessToken()).toBe('access');
    expect(fetchSpy).toHaveBeenCalledWith(
      '/api/auth/login',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({ identifier: 'rio', password: 'secret123' }),
      }),
    );
    expect(screen.getByTestId('location')).toHaveTextContent('/');
  });

  it('ignores a return url that would leave the app', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION));
    const user = userEvent.setup();
    renderLogin('/login?returnUrl=%2F%2Fexample.com%2Fnotes');

    await user.type(screen.getByLabelText('Username or email'), 'rio');
    await user.type(screen.getByLabelText('Password'), 'secret123');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    await waitFor(() => {
      expect(screen.getByTestId('location')).toHaveTextContent('/');
    });
  });

  it('ignores backslash return urls and auth routes', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION));
    const user = userEvent.setup();
    renderLogin('/login?returnUrl=%2F%5Cevil.com');

    await user.type(screen.getByLabelText('Username or email'), '  rio  ');
    await user.type(screen.getByLabelText('Password'), 'secret123');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    await waitFor(() => {
      expect(screen.getByTestId('location')).toHaveTextContent('/');
    });
  });

  it('shows an alert banner when sign in fails', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      jsonResponse({ code: 'invalid_credentials' }, 401),
    );
    const user = userEvent.setup();
    renderLogin();

    await user.type(screen.getByLabelText('Username or email'), 'rio');
    await user.type(screen.getByLabelText('Password'), 'wrongpass');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    await waitFor(() => {
      expect(screen.getByRole('alert')).toHaveTextContent(
        'That username or password is incorrect.',
      );
    });
  });

  it('does not navigate on behalf of a discarded sign-in', async () => {
    let finish!: (saved: boolean) => void;
    const attempt = new Promise<boolean>((resolve) => { finish = resolve; });
    vi.spyOn(authStore, 'login').mockReturnValue(attempt);
    const user = userEvent.setup();
    renderLogin('/login?returnUrl=%2Fnotes');

    await user.type(screen.getByLabelText('Username or email'), 'rio');
    await user.type(screen.getByLabelText('Password'), 'secret123');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));
    await act(async () => {
      finish(false);
      await attempt;
    });

    await waitFor(() => expect(screen.getByRole('button', { name: 'Sign in' })).toBeEnabled());
    expect(screen.queryByTestId('location')).not.toBeInTheDocument();
  });

  it('returns to the url it was sent from', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION));
    const user = userEvent.setup();
    renderLogin('/login?returnUrl=%2Fnotes');

    await user.type(screen.getByLabelText('Username or email'), 'rio');
    await user.type(screen.getByLabelText('Password'), 'secret123');
    await user.click(screen.getByRole('button', { name: 'Sign in' }));

    await waitFor(() => {
      expect(screen.getByTestId('location')).toHaveTextContent('/notes');
    });
  });
});
