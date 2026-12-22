import { QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { StrictMode } from 'react';
import { MemoryRouter } from 'react-router';
import type { AuthSessionResponse } from '@core/api';
import { useAuthStore } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
import { resetI18nStoreForTest, useI18nStore } from '@core/i18n/translator';
import { notebookApi, type Notebook } from '@core/notebooks/notebook-api';
import { createQueryClient } from '@core/query/query-client';
import { Home } from './Home';

const EMPTY_PAGE = { items: [], page: 1, pageSize: 12, totalCount: 0, totalPages: 0 };
const NOTEBOOK = {
  id: '1', ownerUserName: 'rio', ownerDisplayName: 'Rio', slug: 'notes', title: 'Notes',
  description: null, visibility: 'private', createdAtUtc: '2026-01-01', updatedAtUtc: '2026-01-01',
} satisfies Notebook;

function pageWith(title: string) {
  return { ...EMPTY_PAGE, items: [{ ...NOTEBOOK, title, role: null }], totalPages: 1, totalCount: 1 };
}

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
    sessionManager.resetForTest();
    resetI18nStoreForTest();
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('does not show actions for public results while the mine list is loading', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    let finish!: (value: typeof EMPTY_PAGE) => void;
    const pending = new Promise<typeof EMPTY_PAGE>((resolve) => { finish = resolve; });
    vi.spyOn(notebookApi, 'list').mockImplementation((scope) =>
      scope === 'public' ? Promise.resolve(pageWith('Public result')) : pending,
    );
    const user = userEvent.setup();
    renderHome();
    await screen.findByText('Public result');
    await user.click(screen.getByRole('tab', { name: 'My notebooks' }));
    expect(screen.queryByText('Public result')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'More actions' })).not.toBeInTheDocument();
    finish(EMPTY_PAGE);
    await screen.findByText('You have no notebooks yet. Create one.');
  });

  it('refreshes a saved notebook without closing a newer draft', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    let finish!: (value: Notebook) => void;
    let saved = false;
    vi.spyOn(notebookApi, 'list').mockImplementation((scope) => Promise.resolve(
      scope === 'mine' ? pageWith(saved ? 'Saved A' : 'Original') : EMPTY_PAGE,
    ));
    vi.spyOn(notebookApi, 'update').mockImplementation(() => new Promise((resolve) => { finish = resolve; }));
    const user = userEvent.setup();
    renderHome();
    await user.click(screen.getByRole('tab', { name: 'My notebooks' }));
    await user.click(await screen.findByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Edit' }));
    await user.clear(screen.getByLabelText('Title'));
    await user.type(screen.getByLabelText('Title'), 'Saved A');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Edit' }));
    await user.clear(screen.getByLabelText('Title'));
    await user.type(screen.getByLabelText('Title'), 'Draft B');
    saved = true;
    finish({ ...NOTEBOOK, title: 'Saved A' });
    await screen.findByText('Saved A');
    expect(screen.getByLabelText('Title')).toHaveValue('Draft B');
  });

  it('warns before trashing and only sends a confirmed request', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(notebookApi, 'list').mockResolvedValue(pageWith('Notes'));
    const trash = vi.spyOn(notebookApi, 'trash').mockResolvedValue(undefined);
    const user = userEvent.setup();
    renderHome();
    await user.click(screen.getByRole('tab', { name: 'My notebooks' }));
    const requestTrash = async () => {
      await user.click(await screen.findByRole('button', { name: 'More actions' }));
      await user.click(screen.getByRole('menuitem', { name: 'Move to trash' }));
    };
    await requestTrash();
    expect(screen.getByRole('alert')).toHaveTextContent('Restoring it will not restore access.');
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(trash).not.toHaveBeenCalled();
    await requestTrash();
    await user.click(screen.getByRole('button', { name: 'Confirm' }));
    expect(trash).toHaveBeenCalledExactlyOnceWith(NOTEBOOK.id);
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
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });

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
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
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
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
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

  it('shows Access code only for private notebooks and supports card menu keyboard navigation', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url.startsWith('/api/notebooks/public')) {
        return Promise.resolve(jsonResponse(EMPTY_PAGE));
      }
      return Promise.resolve(
        jsonResponse({
          ...EMPTY_PAGE,
          items: [
            {
              id: 'nb-private',
              ownerUserName: 'rio',
              ownerDisplayName: 'Rio',
              slug: 'secret-notes',
              title: 'Secret Notes',
              visibility: 'private',
              updatedAtUtc: '2026-01-01T00:00:00Z',
              description: null,
              role: null,
            },
            {
              id: 'nb-public',
              ownerUserName: 'rio',
              ownerDisplayName: 'Rio',
              slug: 'open-notes',
              title: 'Open Notes',
              visibility: 'public',
              updatedAtUtc: '2026-01-01T00:00:00Z',
              description: null,
              role: null,
            },
          ],
          totalCount: 2,
          totalPages: 1,
        }),
      );
    });

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getByRole('tab', { name: 'My notebooks' })).toBeInTheDocument();
    });

    await user.click(screen.getByRole('tab', { name: 'My notebooks' }));

    await waitFor(() => {
      expect(screen.getByText('Secret Notes')).toBeInTheDocument();
    });

    const menuButtons = screen.getAllByRole('button', { name: 'More actions' });
    await user.click(menuButtons[0]!);

    let menu = screen.getByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Access code' })).toBeInTheDocument();

    const firstItem = within(menu).getByRole('menuitem', { name: 'Edit' });
    expect(firstItem).toHaveFocus();

    await user.keyboard('{End}');
    expect(within(menu).getByRole('menuitem', { name: 'Move to trash' })).toHaveFocus();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();

    await user.click(menuButtons[1]!);
    menu = screen.getByRole('menu');
    expect(within(menu).queryByRole('menuitem', { name: 'Access code' })).not.toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Make private' })).toBeInTheDocument();
  });

  it('clamps out-of-range pagination back to available pages', async () => {
    let page2Calls = 0;
    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url.includes('page=2')) {
        page2Calls += 1;
        return Promise.resolve(jsonResponse({ items: [], page: 2, pageSize: 12, totalCount: 12, totalPages: 1 }));
      }
      return Promise.resolve(
        jsonResponse({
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
          page: 1,
          pageSize: 12,
          totalCount: 13,
          totalPages: 2,
        }),
      );
    });

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getByText('Page 1 of 2')).toBeInTheDocument();
    });

    await user.click(screen.getByRole('button', { name: 'Next' }));

    await waitFor(() => {
      expect(page2Calls).toBe(1);
      expect(screen.getByRole('button', { name: 'Previous' })).toBeDisabled();
    });
    expect(screen.getByText('Ideas')).toBeInTheDocument();
  });

  it('ignores the slash shortcut when a modal is open or a modifier key is held', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(EMPTY_PAGE));

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getAllByRole('tab')).toHaveLength(4);
    });

    const search = screen.getByRole('searchbox');

    await user.keyboard('{Control>}/{/Control}');
    expect(search).not.toHaveFocus();

    await user.click(screen.getByRole('button', { name: 'New notebook' }));
    const titleInput = screen.getByLabelText('Title');
    expect(titleInput).toHaveFocus();

    await user.keyboard('/');
    expect(search).not.toHaveFocus();
  });

  it('preserves the workspace search and open modal when another tab rotates the same session refresh token', async () => {
    localStorage.setItem(
      'sharpnote.session',
      JSON.stringify({
        sessionId: SESSION.sessionId,
        refreshToken: SESSION.refreshToken,
        refreshTokenExpiresAtUtc: SESSION.refreshTokenExpiresAtUtc,
      }),
    );
    sessionManager.resetForTest();
    useAuthStore.setState({
      status: 'authenticated',
      user: SESSION.user,
      sessionId: SESSION.sessionId,
      error: null,
    });
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(EMPTY_PAGE));

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getAllByRole('tab')).toHaveLength(4);
    });

    const search = screen.getByRole('searchbox');
    await user.type(search, 'draft-search');
    await user.click(screen.getByRole('button', { name: 'New notebook' }));
    await user.type(screen.getByLabelText('Title'), 'In progress');

    const nextPayload = JSON.stringify({
      sessionId: SESSION.sessionId,
      refreshToken: 'rotated-refresh',
      refreshTokenExpiresAtUtc: '2099-12-23T00:00:00+00:00',
    });

    act(() => {
      localStorage.setItem('sharpnote.session', nextPayload);
      window.dispatchEvent(
        new StorageEvent('storage', {
          key: 'sharpnote.session',
          newValue: nextPayload,
          storageArea: localStorage,
        }),
      );
    });

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.getByLabelText('Title')).toHaveValue('In progress');
    expect(screen.getByRole('searchbox')).toHaveValue('draft-search');
  });

  it('shows manage actions for manage collaborators in Shared with me, Edit and Leave for write, and Leave only for read', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url === '/api/notebooks/shared/invitations') {
        return Promise.resolve(jsonResponse([]));
      }
      if (url.startsWith('/api/notebooks/shared?')) {
        return Promise.resolve(
          jsonResponse({
            ...EMPTY_PAGE,
            items: [
              {
                id: 's-manage',
                ownerUserName: 'ada',
                ownerDisplayName: 'Ada',
                slug: 'team-doc',
                title: 'Team Doc',
                visibility: 'private',
                updatedAtUtc: '2026-01-01T00:00:00Z',
                description: null,
                role: 'manage',
              },
              {
                id: 's-write',
                ownerUserName: 'ada',
                ownerDisplayName: 'Ada',
                slug: 'write-doc',
                title: 'Write Doc',
                visibility: 'private',
                updatedAtUtc: '2026-01-01T00:00:00Z',
                description: null,
                role: 'write',
              },
              {
                id: 's-read',
                ownerUserName: 'ada',
                ownerDisplayName: 'Ada',
                slug: 'read-doc',
                title: 'Read Doc',
                visibility: 'private',
                updatedAtUtc: '2026-01-01T00:00:00Z',
                description: null,
                role: 'read',
              },
            ],
            totalCount: 3,
            totalPages: 1,
          }),
        );
      }
      return Promise.resolve(jsonResponse(EMPTY_PAGE));
    });

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getByRole('tab', { name: 'Shared with me' })).toBeInTheDocument();
    });

    await user.click(screen.getByRole('tab', { name: 'Shared with me' }));

    await waitFor(() => {
      expect(screen.getByText('Team Doc')).toBeInTheDocument();
    });

    const menuButtons = screen.getAllByRole('button', { name: 'More actions' });
    expect(menuButtons).toHaveLength(3);

    await user.click(menuButtons[0]!);
    let menu = screen.getByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Edit' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Change URL slug' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Share' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Access code' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Make public' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Leave shared notebook' })).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Move to trash' })).not.toBeInTheDocument();

    await user.click(menuButtons[1]!);
    menu = screen.getByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Edit' })).toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Leave shared notebook' })).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Share' })).not.toBeInTheDocument();

    await user.click(menuButtons[2]!);
    menu = screen.getByRole('menu');
    expect(within(menu).queryByRole('menuitem', { name: 'Edit' })).not.toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Leave shared notebook' })).toBeInTheDocument();
  });

  it('declines a pending invitation and leaves a shared notebook after confirmation', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    let declined = false;
    let left = false;
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/notebooks/nb-inv/invitations/inv-1/decline' && method === 'POST') {
        declined = true;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url === '/api/notebooks/s-read/shares/leave' && method === 'POST') {
        left = true;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url === '/api/notebooks/shared/invitations') {
        return Promise.resolve(
          jsonResponse(
            declined
              ? []
              : [
                  {
                    id: 'inv-1',
                    notebookId: 'nb-inv',
                    title: 'Invited Book',
                    ownerUserName: 'ada',
                    ownerDisplayName: 'Ada',
                    role: 'read',
                    grantedAtUtc: '2026-01-01T00:00:00Z',
                  },
                ],
          ),
        );
      }
      if (url.startsWith('/api/notebooks/shared?')) {
        return Promise.resolve(
          jsonResponse({
            ...EMPTY_PAGE,
            items: left
              ? []
              : [
                  {
                    id: 's-read',
                    ownerUserName: 'ada',
                    ownerDisplayName: 'Ada',
                    slug: 'read-doc',
                    title: 'Read Doc',
                    visibility: 'private',
                    updatedAtUtc: '2026-01-01T00:00:00Z',
                    description: null,
                    role: 'read',
                  },
                ],
            totalCount: left ? 0 : 1,
            totalPages: left ? 0 : 1,
          }),
        );
      }
      return Promise.resolve(jsonResponse(EMPTY_PAGE));
    });

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getByRole('tab', { name: 'Shared with me' })).toBeInTheDocument();
    });
    await user.click(screen.getByRole('tab', { name: 'Shared with me' }));

    expect(await screen.findByText('Invited Book')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Decline' }));
    await waitFor(() => expect(screen.queryByText('Invited Book')).not.toBeInTheDocument());

    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Leave shared notebook' }));
    await user.click(screen.getByRole('button', { name: 'Confirm' }));

    await waitFor(() => expect(screen.queryByText('Read Doc')).not.toBeInTheDocument());
    expect(fetchSpy).toHaveBeenCalledWith(
      '/api/notebooks/nb-inv/invitations/inv-1/decline',
      expect.objectContaining({ method: 'POST' }),
    );
    expect(fetchSpy).toHaveBeenCalledWith(
      '/api/notebooks/s-read/shares/leave',
      expect.objectContaining({ method: 'POST' }),
    );
  });

  it('refreshes the notebook list when clicking the refresh button', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    let version = 1;
    vi.spyOn(notebookApi, 'list').mockImplementation(() =>
      Promise.resolve(pageWith(version === 1 ? 'First version' : 'Updated version')),
    );

    const user = userEvent.setup();
    renderHome();

    expect(await screen.findByText('First version')).toBeInTheDocument();

    version = 2;
    await user.click(screen.getByRole('button', { name: 'Refresh notebooks' }));

    expect(await screen.findByText('Updated version')).toBeInTheDocument();
  });

  it('raises the card stacking order while its actions menu is open', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(notebookApi, 'list').mockResolvedValue(pageWith('Notes'));

    const user = userEvent.setup();
    renderHome();

    await user.click(screen.getByRole('tab', { name: 'My notebooks' }));
    const menuButton = await screen.findByRole('button', { name: 'More actions' });
    const card = menuButton.closest('li')!;

    expect(card).not.toHaveClass('z-10');

    await user.click(menuButton);
    expect(card).toHaveClass('z-10');

    await user.keyboard('{Escape}');
    expect(card).not.toHaveClass('z-10');
  });
});
