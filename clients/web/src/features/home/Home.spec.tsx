import { QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { StrictMode } from 'react';
import { MemoryRouter } from 'react-router';
import type { AuthSessionResponse } from '@core/api';
import { sessionRefresher } from '@core/auth/session-refresher';
import { tokenStorage } from '@core/auth/token-storage';
import { resetI18nStoreForTest, useI18nStore } from '@core/i18n/translator';
import { createQueryClient } from '@core/query/query-client';
import { Home } from './Home';

const EMPTY_PAGE = { items: [], page: 1, pageSize: 12, totalCount: 0, totalPages: 0 };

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

function jsonResponse(data: unknown, status = 200): Response {
  const text = data === null || data === undefined ? '' : JSON.stringify(data);
  return new Response(text, {
    status,
    headers: text ? { 'Content-Type': 'application/json' } : undefined,
  });
}

function renderHome() {
  const queryClient = createQueryClient();
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>
        <Home />
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('Home', () => {
  beforeEach(() => {
    localStorage.clear();
    tokenStorage.resetForTest();
    sessionRefresher.resetForTest();
    resetI18nStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('loads the public notebooks and offers only that tab to a guest', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      jsonResponse({
        ...EMPTY_PAGE,
        items: [
          {
            id: '1',
            ownerUserName: 'ada',
            ownerDisplayName: 'Ada',
            slug: 'ideas',
            title: 'Ideas',
            visibility: 'public',
            updatedAtUtc: '2026-01-01T00:00:00Z',
            description: null,
            role: null,
          },
        ],
        totalCount: 1,
        totalPages: 1,
      }),
    );

    renderHome();

    await waitFor(() => {
      expect(screen.getByText('Ideas')).toBeInTheDocument();
    });

    expect(screen.getByRole('searchbox')).toBeInTheDocument();
    expect(screen.getAllByRole('tab')).toHaveLength(1);
  });

  it('re-renders in the other language', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(EMPTY_PAGE));

    renderHome();

    await waitFor(() => {
      expect(screen.getByText('No public notebooks yet.')).toBeInTheDocument();
    });

    const input = screen.getByRole('searchbox');
    expect(input).toHaveAttribute('placeholder', 'Search your notes…');

    act(() => {
      useI18nStore.getState().use('zh');
    });

    expect(input).toHaveAttribute('placeholder', '搜索笔记…');
  });

  it('opens the create modal and creates a notebook for signed-in users', async () => {
    tokenStorage.save(SESSION);

    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url.startsWith('/api/notebooks/public')) {
        return Promise.resolve(jsonResponse(EMPTY_PAGE));
      }
      if (url.startsWith('/api/notebooks') && (!init?.method || init.method === 'GET')) {
        return Promise.resolve(
          jsonResponse({
            ...EMPTY_PAGE,
            items: [
              {
                id: '2',
                ownerUserName: 'rio',
                ownerDisplayName: 'Rio',
                slug: 'my-notes',
                title: 'My Notes',
                visibility: 'private',
                updatedAtUtc: '2026-01-01T00:00:00Z',
                description: null,
                role: null,
              },
            ],
            totalCount: 1,
            totalPages: 1,
          }),
        );
      }
      if (url === '/api/notebooks' && init?.method === 'POST') {
        return Promise.resolve(
          jsonResponse({
            id: '2',
            ownerUserName: 'rio',
            ownerDisplayName: 'Rio',
            slug: 'my-notes',
            title: 'My Notes',
            visibility: 'private',
            updatedAtUtc: '2026-01-01T00:00:00Z',
            createdAtUtc: '2026-01-01T00:00:00Z',
            description: null,
          }),
        );
      }
      return Promise.resolve(jsonResponse(EMPTY_PAGE));
    });

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getAllByRole('tab')).toHaveLength(4);
    });

    await user.click(screen.getByRole('button', { name: 'New notebook' }));
    await user.type(screen.getByLabelText('Title'), 'My Notes');
    expect(screen.getByLabelText('URL slug')).toHaveValue('my-notes');

    await user.click(screen.getByRole('button', { name: 'Create' }));

    await waitFor(() => {
      expect(screen.getByText('My Notes')).toBeInTheDocument();
    });

    expect(fetchSpy).toHaveBeenCalledWith(
      '/api/notebooks',
      expect.objectContaining({
        method: 'POST',
        body: JSON.stringify({
          title: 'My Notes',
          description: null,
          slug: 'my-notes',
          visibility: 'private',
        }),
      }),
    );
  });

  it('loads pending invitations only in Shared with me and refreshes the shared list on acceptance', async () => {
    tokenStorage.save(SESSION);
    let accepted = false;
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url === '/api/notebooks/shared/invitations') {
        return Promise.resolve(
          jsonResponse(
            accepted
              ? []
              : [
                  {
                    id: 'invite-1',
                    notebookId: '1',
                    title: 'Notes',
                    ownerUserName: 'ada',
                    ownerDisplayName: 'Ada',
                    role: 'read',
                  },
                ],
          ),
        );
      }
      if (url === '/api/notebooks/1/invitations/invite-1/accept' && init?.method === 'POST') {
        accepted = true;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url.startsWith('/api/notebooks/shared?') && accepted) {
        return Promise.resolve(
          jsonResponse({
            ...EMPTY_PAGE,
            items: [
              {
                id: '1',
                title: 'Notes',
                ownerUserName: 'ada',
                ownerDisplayName: 'Ada',
                slug: 'notes',
                visibility: 'private',
                updatedAtUtc: '2026-01-01T00:00:00Z',
                description: null,
                role: 'read',
              },
            ],
            totalCount: 1,
            totalPages: 1,
          }),
        );
      }
      return Promise.resolve(jsonResponse(EMPTY_PAGE));
    });

    const user = userEvent.setup();
    renderHome();
    await screen.findByText('No public notebooks yet.');
    expect(fetchSpy).not.toHaveBeenCalledWith(
      '/api/notebooks/shared/invitations',
      expect.anything(),
    );

    await user.click(screen.getByRole('tab', { name: 'Shared with me' }));
    const pending = await screen.findByRole('region', { name: 'Pending invitations' });
    const accept = await within(pending).findByRole('button', { name: 'Accept' });
    expect(within(pending).getByText('Notes')).toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Notes' })).not.toBeInTheDocument();

    await user.click(accept);

    expect(await screen.findByRole('heading', { name: 'Notes' })).toBeInTheDocument();
    await waitFor(() => expect(pending).not.toBeInTheDocument());
  });

  it('shows a skeleton status while loading and a clear-search action when a search is empty', async () => {
    let resolveFetch!: (response: Response) => void;
    vi.spyOn(globalThis, 'fetch').mockImplementation(
      () =>
        new Promise<Response>((resolve) => {
          resolveFetch = resolve;
        }),
    );

    const user = userEvent.setup();
    renderHome();

    expect(screen.getByRole('status')).toHaveTextContent('Loading…');

    resolveFetch(jsonResponse(EMPTY_PAGE));
    await waitFor(() => {
      expect(screen.getByText('No public notebooks yet.')).toBeInTheDocument();
    });

    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(EMPTY_PAGE));
    const search = screen.getByRole('searchbox');
    await user.type(search, 'missing{Enter}');

    await waitFor(() => {
      expect(screen.getByText('No notebooks match your search.')).toBeInTheDocument();
    });

    const clearButtons = screen.getAllByRole('button', { name: 'Clear search' });
    expect(clearButtons).toHaveLength(2);
    await user.click(clearButtons[1]!);
    expect(search).toHaveValue('');
  });

  it('keeps the create modal open inside StrictMode', async () => {
    tokenStorage.save(SESSION);
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(EMPTY_PAGE));

    const user = userEvent.setup();
    const queryClient = createQueryClient();
    render(
      <StrictMode>
        <QueryClientProvider client={queryClient}>
          <MemoryRouter>
            <Home />
          </MemoryRouter>
        </QueryClientProvider>
      </StrictMode>,
    );

    await waitFor(() => {
      expect(screen.getAllByRole('tab')).toHaveLength(4);
    });

    await user.click(screen.getByRole('button', { name: 'New notebook' }));

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.getByLabelText('Title')).toBeInTheDocument();
  });
});
