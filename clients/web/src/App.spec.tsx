import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router';
import type { AuthSessionResponse } from '@core/api';
import { sessionRefresher } from '@core/auth/session-refresher';
import { tokenStorage } from '@core/auth/token-storage';
import { resetI18nStoreForTest, useI18nStore } from '@core/i18n/translator';
import { createQueryClient } from '@core/query/query-client';
import { resetThemeStoreForTest } from '@core/theme/theme-store';
import { App } from './App';
import { AuthRoute, GuestRoute } from './routes';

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
  const body = data === null || data === undefined ? null : JSON.stringify(data);
  return new Response(body, {
    status,
    headers: body ? { 'Content-Type': 'application/json' } : undefined,
  });
}

function renderApp(initialEntries: string[] = ['/']) {
  const queryClient = createQueryClient();
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={initialEntries}>
        <Routes>
          <Route element={<App />}>
            <Route path="/" element={<LocationProbe />} />
            <Route path="/notes" element={<LocationProbe />} />
            <Route
              path="/protected"
              element={
                <AuthRoute>
                  <LocationProbe />
                </AuthRoute>
              }
            />
            <Route
              path="/login"
              element={
                <GuestRoute>
                  <LocationProbe />
                </GuestRoute>
              }
            />
          </Route>
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('App', () => {
  beforeEach(() => {
    localStorage.clear();
    tokenStorage.resetForTest();
    sessionRefresher.resetForTest();
    resetI18nStoreForTest();
    resetThemeStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('renders the brand', () => {
    renderApp(['/']);

    expect(screen.getByText('SharpNote')).toBeInTheDocument();
  });

  it('sends the visitor to the sign-in page with the page they are on', () => {
    renderApp(['/notes']);

    const signIn = screen.getByRole('link', { name: useI18nStore.getState().t('header.signIn') });
    expect(signIn).toHaveAttribute('href', '/login?returnUrl=%2Fnotes');
  });

  it('redirects anonymous visitors away from protected routes and signed-in users away from guest routes', () => {
    renderApp(['/protected']);
    expect(screen.getByTestId('location')).toHaveTextContent('/login?returnUrl=%2Fprotected');

    localStorage.setItem('sharpnote.session', JSON.stringify(SESSION));
    tokenStorage.resetForTest();
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION.user));

    renderApp(['/login']);
    expect(screen.getAllByTestId('location')[1]).toHaveTextContent('/');
  });

  it('keeps sign out in the account menu until the visitor opens it', async () => {
    localStorage.setItem('sharpnote.session', JSON.stringify(SESSION));
    tokenStorage.resetForTest();

    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION.user));

    const user = userEvent.setup();
    renderApp(['/notes']);

    expect(screen.queryByRole('menu')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /Rio/i }));
    expect(screen.getByRole('menu')).toHaveTextContent(useI18nStore.getState().t('header.signOut'));
  });

  it('leaves a protected page without waiting for the server to revoke the session', async () => {
    localStorage.setItem('sharpnote.session', JSON.stringify(SESSION));
    tokenStorage.resetForTest();

    let resolveLogout!: (response: Response) => void;
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url === '/api/auth/me') {
        return Promise.resolve(jsonResponse(SESSION.user));
      }
      if (url === '/api/auth/logout') {
        return new Promise<Response>((resolve) => {
          resolveLogout = resolve;
        });
      }
      return Promise.resolve(jsonResponse(null, 404));
    });

    const user = userEvent.setup();
    renderApp(['/notes']);

    await user.click(screen.getByRole('button', { name: /Rio/i }));
    await user.click(
      screen.getByRole('menuitem', { name: useI18nStore.getState().t('header.signOut') }),
    );

    await waitFor(() => {
      expect(screen.getByTestId('location')).toHaveTextContent('/login');
    });

    expect(fetchSpy).toHaveBeenCalledWith('/api/auth/logout', expect.anything());
    resolveLogout(jsonResponse(null, 204));
  });
});
