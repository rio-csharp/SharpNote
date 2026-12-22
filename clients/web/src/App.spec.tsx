import { QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter, Route, Routes, useLocation } from 'react-router';
import type { AuthSessionResponse } from '@core/api';
import { useAuthStore } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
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
  sessionId: 'sess-1',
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

    sessionManager.resetForTest();
    resetI18nStoreForTest();
    resetThemeStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('keeps public routes open when storage is inaccessible', async () => {
    vi.spyOn(Storage.prototype, 'getItem').mockImplementation(() => {
      throw new DOMException('Denied', 'SecurityError');
    });
    sessionManager.resetForTest();
    renderApp(['/']);
    expect(await screen.findByRole('alert')).toHaveTextContent(translate('auth.unavailable'));
    expect(screen.getByTestId('location')).toHaveTextContent('/');
    expect(
      screen.queryByRole('link', { name: translate('header.signIn') }),
    ).not.toBeInTheDocument();
  });

  it.each(['/login', '/protected'])(
    'blocks %s without Web Locks and lets the user retry',
    async (path) => {
      const locks = navigator.locks;
      Object.defineProperty(navigator, 'locks', { configurable: true, value: undefined });
      sessionManager.resetForTest();
      renderApp([path]);
      expect(await screen.findByRole('alert')).toHaveTextContent(translate('auth.unavailable'));
      expect(screen.queryByTestId('location')).not.toBeInTheDocument();
      Object.defineProperty(navigator, 'locks', { configurable: true, value: locks });
      await userEvent.click(screen.getByRole('button', { name: translate('notebooks.retry') }));
      expect(await screen.findByTestId('location')).toHaveTextContent('/login');
      expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    },
  );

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
    expect(
      screen.queryByRole('link', { name: translate('header.github') }),
    ).not.toBeInTheDocument();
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

    useAuthStore.setState({
      status: 'authenticated',
      user: SESSION.user,
      sessionId: SESSION.sessionId,
      error: null,
    });
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION.user));

    renderApp(['/login?returnUrl=%2Fnotes%3Fa%3D1']);
    expect(screen.getAllByTestId('location')[1]).toHaveTextContent('/notes?a=1');
  });

  it('keeps protected content hidden until the user retries a failed restore', async () => {
    localStorage.setItem('sharpnote.session', JSON.stringify(SESSION));
    sessionManager.resetForTest();
    const fetchSpy = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(jsonResponse(null, 503))
      .mockResolvedValueOnce(jsonResponse(SESSION));
    renderApp(['/protected']);
    expect(await screen.findByRole('alert')).toHaveTextContent(translate('auth.restoreFailed'));
    expect(screen.queryByTestId('location')).not.toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: translate('notebooks.retry') }));
    expect(await screen.findByTestId('location')).toHaveTextContent('/protected');
    expect(screen.queryByRole('alert')).not.toBeInTheDocument();
    expect(fetchSpy).toHaveBeenCalledTimes(2);
  });

  it('leaves public routes accessible when restoring a session fails', async () => {
    localStorage.setItem('sharpnote.session', JSON.stringify(SESSION));
    sessionManager.resetForTest();
    vi.spyOn(globalThis, 'fetch').mockRejectedValue(new TypeError('offline'));
    renderApp(['/']);
    expect(await screen.findByRole('alert')).toBeInTheDocument();
    expect(screen.getByTestId('location')).toHaveTextContent('/');
  });

  function renderSignedInRoute(path: string) {
    useAuthStore.setState({
      status: 'authenticated',
      user: SESSION.user,
      sessionId: SESSION.sessionId,
    });
    render(
      <QueryClientProvider client={createQueryClient()}>
        <MemoryRouter initialEntries={[path]}>
          <AppRoutes />
        </MemoryRouter>
      </QueryClientProvider>,
    );
  }

  function switchAccount() {
    act(() =>
      useAuthStore.setState({
        status: 'authenticated',
        sessionId: 'changed',
        user: { ...SESSION.user, id: 'other', displayName: 'Ada' },
      }),
    );
  }

  it('discards the previous account’s PAT dialog even if creation finishes after switching', async () => {
    let finish!: (response: Response) => void;
    const pending = new Promise<Response>((resolve) => {
      finish = resolve;
    });
    vi.spyOn(globalThis, 'fetch').mockImplementation((_, init) =>
      init?.method === 'POST' ? pending : Promise.resolve(jsonResponse([])),
    );
    renderSignedInRoute('/settings/tokens');
    const user = userEvent.setup();
    await user.click(await screen.findByRole('button', { name: translate('tokens.new') }));
    await user.type(screen.getByLabelText(translate('tokens.fieldName')), 'Pi');
    await user.click(screen.getByRole('button', { name: translate('tokens.create') }));
    expect(await screen.findByText(translate('tokens.creating'))).toBeInTheDocument();
    switchAccount();
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    await act(async () => {
      finish(jsonResponse({ plaintextToken: 'first-account-only' }));
      await pending;
    });
    expect(screen.queryByText('first-account-only')).not.toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: translate('tokens.new') }));
    expect(screen.getByLabelText(translate('tokens.fieldName'))).toHaveValue('');
  });

  it('reloads OAuth consent and resets the selected tier on account change', async () => {
    const context = {
      clientId: 'example',
      clientName: 'Example',
      redirectUri: 'https://example.com/callback',
      resource: 'https://note.example.com/mcp',
      scopes: ['mcp:read', 'mcp:write', 'mcp:manage'],
    };
    const fetchSpy = vi
      .spyOn(globalThis, 'fetch')
      .mockResolvedValueOnce(jsonResponse({ ...context, hasActiveGrant: true }))
      .mockResolvedValueOnce(jsonResponse({ ...context, hasActiveGrant: false }));
    renderSignedInRoute('/connect/authorize?client_id=example');
    expect(await screen.findByRole('note')).toBeInTheDocument();
    await userEvent.click(screen.getByRole('radio', { name: translate('tokens.scopeManage') }));
    switchAccount();
    expect(await screen.findByRole('radio', { name: translate('tokens.scopeRead') })).toBeChecked();
    expect(screen.queryByRole('note')).not.toBeInTheDocument();
    expect(fetchSpy).toHaveBeenCalledTimes(2);
  });

  it('hydrates a stored refresh session on reload without flashing sign-in controls', async () => {
    localStorage.setItem(
      'sharpnote.session',
      JSON.stringify({
        sessionId: 'sess-1',
        refreshToken: 'refresh',
        refreshTokenExpiresAtUtc: SESSION.refreshTokenExpiresAtUtc,
      }),
    );
    sessionManager.resetForTest();

    let resolveRefresh: ((response: Response) => void) | undefined;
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

    await waitFor(() => expect(resolveRefresh).toBeTypeOf('function'));
    resolveRefresh!(jsonResponse(SESSION));

    await waitFor(() => {
      expect(screen.getByRole('button', { name: /Rio/i })).toBeInTheDocument();
    });

    expect(fetchSpy).toHaveBeenCalledWith(
      '/api/auth/refresh',
      expect.objectContaining({ method: 'POST' }),
    );
  });

  it('keeps sign out in the account menu until the visitor opens it', async () => {
    localStorage.setItem(
      'sharpnote.session',
      JSON.stringify({
        sessionId: SESSION.sessionId,
        refreshToken: SESSION.refreshToken,
        refreshTokenExpiresAtUtc: SESSION.refreshTokenExpiresAtUtc,
      }),
    );
    sessionManager.resetForTest();
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(SESSION));

    const user = userEvent.setup();
    renderApp(['/notes']);

    expect(screen.queryByRole('menu')).not.toBeInTheDocument();

    await user.click(await screen.findByRole('button', { name: /Rio/i }));
    expect(screen.getByRole('menu')).toHaveTextContent(translate('header.signOut'));
  });

  it('reports logout failure with retry and leaves only after server confirms logout', async () => {
    localStorage.setItem(
      'sharpnote.session',
      JSON.stringify({
        sessionId: SESSION.sessionId,
        refreshToken: SESSION.refreshToken,
        refreshTokenExpiresAtUtc: SESSION.refreshTokenExpiresAtUtc,
      }),
    );
    sessionManager.resetForTest();

    let logoutCalls = 0;
    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url === '/api/auth/refresh') {
        return Promise.resolve(jsonResponse(SESSION));
      }
      if (url === '/api/auth/logout') {
        logoutCalls += 1;
        return Promise.resolve(jsonResponse(null, logoutCalls === 1 ? 503 : 204));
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

    await user.click(await screen.findByRole('button', { name: /Rio/i }));
    await user.click(screen.getByRole('menuitem', { name: translate('header.signOut') }));

    await waitFor(() => {
      expect(screen.getByRole('alert')).toBeInTheDocument();
    });
    expect(screen.getByTestId('location')).toHaveTextContent('/notes');
    expect(localStorage.getItem('sharpnote.session')).not.toBeNull();

    await user.click(screen.getByRole('button', { name: translate('notebooks.retry') }));

    await waitFor(() => {
      expect(screen.getByTestId('location')).toHaveTextContent('/login');
    });
    expect(queryClient.getQueryData(['notebooks', SESSION.user.id])).toBeUndefined();
    expect(localStorage.getItem('sharpnote.session')).toBeNull();
  });
});
