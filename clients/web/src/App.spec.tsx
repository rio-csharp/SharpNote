import { QueryClientProvider } from '@tanstack/react-query';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router';
import type { AuthSessionResponse } from '@core/api';
import { sessionRefresher } from '@core/auth/session-refresher';
import { tokenStorage } from '@core/auth/token-storage';
import { resetI18nStoreForTest, translate } from '@core/i18n/translator';
import { createQueryClient } from '@core/query/query-client';
import { resetThemeStoreForTest } from '@core/theme/theme-store';
import { App } from './App';
import { AppRoutes, AuthRoute, GuestRoute } from './routes';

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
  return <div data-testid="location">{location.pathname + location.search + location.hash}</div>;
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

  it('shows the GitHub repository link to the left of the theme toggle on the home page only', () => {
    const { unmount } = renderApp(['/']);

    const githubLink = screen.getByRole('link', { name: translate('header.github') });
    const themeButton = screen.getByRole('button', { name: translate('header.theme') });
    expect(githubLink).toHaveAttribute('href', 'https://github.com/rio-csharp/SharpNote');
    expect(githubLink).toHaveAttribute('target', '_blank');
    expect(githubLink).toHaveAttribute('rel', 'noopener noreferrer');
    expect(githubLink.nextElementSibling).toBe(themeButton);

    unmount();

    renderApp(['/notes']);
    expect(screen.queryByRole('link', { name: translate('header.github') })).not.toBeInTheDocument();
  });

  it('sends the visitor to the sign-in page with the page they are on', () => {
    renderApp(['/notes']);

    const signIn = screen.getByRole('link', { name: translate('header.signIn') });
    expect(signIn).toHaveAttribute('href', '/login?returnUrl=%2Fnotes');
    expect(screen.getByRole('link', { name: translate('header.signUp') })).toHaveAttribute(
      'href',
      '/register?returnUrl=%2Fnotes',
    );
  });

  it('resumes OAuth consent after switching from login to registration', async () => {
    const user = userEvent.setup();
    const destination = '/connect/authorize?client_id=client&state=a%2Bb#consent';
    const search = `?returnUrl=${encodeURIComponent(destination)}`;
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION));
    render(
      <QueryClientProvider client={createQueryClient()}>
        <MemoryRouter initialEntries={[destination]}>
          <LocationProbe />
          <AppRoutes />
        </MemoryRouter>
      </QueryClientProvider>,
    );
    await waitFor(() =>
      expect(screen.getByTestId('location')).toHaveTextContent(`/login${search}`),
    );
    await user.click(await screen.findByRole('link', { name: translate('login.toRegister') }));
    await waitFor(() =>
      expect(screen.getByTestId('location')).toHaveTextContent(`/register${search}`),
    );
    await user.type(await screen.findByLabelText('Email'), 'rio@example.com');
    expect(screen.getByRole('link', { name: translate('register.toLogin') })).toHaveAttribute(
      'href',
      `/login${search}`,
    );
    await user.type(screen.getByLabelText('Username'), 'rio');
    await user.type(screen.getByLabelText('Display name'), 'Rio');
    await user.type(screen.getByLabelText('Password'), 'secret123');
    await user.click(screen.getByRole('button', { name: 'Create account' }));
    await waitFor(() => expect(screen.getByTestId('location')).toHaveTextContent(destination));
  });

  it('redirects anonymous visitors away from protected routes and signed-in users away from guest routes', () => {
    renderApp(['/protected']);
    expect(screen.getByTestId('location')).toHaveTextContent('/login?returnUrl=%2Fprotected');

    tokenStorage.save(SESSION);
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION.user));

    renderApp(['/login?returnUrl=%2Fnotes%3Fa%3D1']);
    expect(screen.getAllByTestId('location')[1]).toHaveTextContent('/notes?a=1');
  });

  it('hydrates a stored refresh session on reload without flashing sign-in controls', async () => {
    localStorage.setItem(
      'sharpnote.session',
      JSON.stringify({
        version: 3,
        revision: 1,
        sessionId: 'session-1',
        refresh: {
          refreshToken: 'refresh',
          refreshTokenExpiresAtUtc: SESSION.refreshTokenExpiresAtUtc,
        },
      }),
    );
    tokenStorage.resetForTest();

    let resolveRefresh!: (response: Response) => void;
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation(
      () =>
        new Promise<Response>((resolve) => {
          resolveRefresh = resolve;
        }),
    );
    renderApp(['/notes']);

    expect(
      screen.queryByRole('link', { name: translate('header.signIn') }),
    ).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: translate('header.account') })).toBeInTheDocument();

    resolveRefresh(jsonResponse(SESSION));

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Rio/i })).toBeInTheDocument();
    });

    expect(fetchSpy).toHaveBeenCalledWith(
      '/api/auth/refresh',
      expect.objectContaining({ method: 'POST' }),
    );
  });

  it('keeps sign out in the account menu until the visitor opens it', async () => {
    tokenStorage.save(SESSION);
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION.user));

    const user = userEvent.setup();
    renderApp(['/notes']);

    expect(screen.queryByRole('menu')).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: /Rio/i }));
    expect(screen.getByRole('menu')).toHaveTextContent(translate('header.signOut'));
  });

  it('leaves a protected page and clears cached queries without waiting for the server to revoke the session', async () => {
    tokenStorage.save(SESSION);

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

    const queryClient = createQueryClient();
    queryClient.setQueryData(['notebooks', SESSION.user.id], { items: ['cached'] });

    const user = userEvent.setup();
    render(
      <QueryClientProvider client={queryClient}>
        <MemoryRouter initialEntries={['/notes']}>
          <Routes>
            <Route element={<App />}>
              <Route path="/notes" element={<LocationProbe />} />
              <Route path="/login" element={<LocationProbe />} />
            </Route>
          </Routes>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    await user.click(screen.getByRole('button', { name: /Rio/i }));
    await user.click(screen.getByRole('menuitem', { name: translate('header.signOut') }));

    await waitFor(() => {
      expect(screen.getByTestId('location')).toHaveTextContent('/login');
    });

    expect(queryClient.getQueryData(['notebooks', SESSION.user.id])).toBeUndefined();
    expect(fetchSpy).toHaveBeenCalledWith('/api/auth/logout', expect.anything());
    resolveLogout(jsonResponse(null, 204));
  });
});
