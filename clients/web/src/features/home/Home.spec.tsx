import { QueryClientProvider } from '@tanstack/react-query';
import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { StrictMode } from 'react';
import { MemoryRouter, useLocation } from 'react-router';
import type { AuthSessionResponse } from '@core/api';
import { useAuthStore } from '@core/auth/auth-store';
import { sessionManager } from '@core/auth/session-manager';
import { resetI18nStoreForTest, useI18nStore } from '@core/i18n/translator';
import { notebookApi, type Notebook, type NotebookPage, type NotebookSummary } from '@core/notebooks/notebook-api';
import { createQueryClient } from '@core/query/query-client';
import { Home } from './Home';

const EMPTY_PAGE: NotebookPage = {
  items: [],
  page: 1,
  pageSize: 12,
  totalCount: 0,
  totalPages: 0,
};

const NOTEBOOK: Notebook = {
  id: '1',
  ownerUserName: 'rio',
  ownerDisplayName: 'Rio',
  slug: 'notes',
  title: 'Notes',
  icon: null,
  description: null,
  visibility: 'private',
  createdAtUtc: '2026-01-01T00:00:00Z',
  updatedAtUtc: '2026-01-01T00:00:00Z',
};

function summary(overrides: Partial<NotebookSummary> = {}): NotebookSummary {
  return {
    id: '1',
    ownerUserName: 'rio',
    ownerDisplayName: 'Rio',
    slug: 'notes',
    title: 'Notes',
    icon: null,
    description: null,
    visibility: 'private',
    lastActivityAtUtc: '2026-01-01T00:00:00Z',
    ...overrides,
  };
}

function pageWith(title: string, overrides: Partial<NotebookSummary> = {}): NotebookPage {
  return { ...EMPTY_PAGE, items: [summary({ title, ...overrides })], totalPages: 1, totalCount: 1 };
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

function LocationProbe() {
  const location = useLocation();
  return <div data-testid="location">{location.pathname + location.search}</div>;
}

function renderHome(initialEntry = '/', queryClient = createQueryClient()) {
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialEntry]}>
        <Home />
        <LocationProbe />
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

  it('defaults signed-in users to My notebooks and exposes tabs in order without invitations', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(notebookApi, 'list').mockImplementation((scope) =>
      Promise.resolve(scope === 'mine' ? pageWith('My Book') : EMPTY_PAGE),
    );

    renderHome();
    expect(await screen.findByText('My Book')).toBeInTheDocument();

    const tabs = screen.getAllByRole('tab');
    expect(tabs.map((tab) => tab.textContent)).toEqual([
      'My notebooks',
      'Shared with me',
      'Public notebooks',
      'Trash',
    ]);
    expect(tabs[0]).toHaveAttribute('aria-selected', 'true');
  });

  it('hides the tab bar for guests and loads public notebooks', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(
      jsonResponse({
        ...EMPTY_PAGE,
        items: [summary({ ownerUserName: 'ada', ownerDisplayName: 'Ada', slug: 'ideas', title: 'Ideas', visibility: 'public' })],
        totalCount: 1,
        totalPages: 1,
      }),
    );

    renderHome();

    await waitFor(() => {
      expect(screen.getByText('Ideas')).toBeInTheDocument();
    });

    expect(screen.queryByRole('tab')).not.toBeInTheDocument();
    expect(screen.getByRole('searchbox')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Search notes' })).not.toBeInTheDocument();
  });

  it('syncs tab, filter query, and page with URL query parameters and clears query on tab switch', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(notebookApi, 'list').mockResolvedValue(EMPTY_PAGE);

    const user = userEvent.setup();
    renderHome('/?tab=public&q=alpha&page=2');

    await waitFor(() => {
      expect(screen.getByRole('tab', { name: 'Public notebooks' })).toHaveAttribute('aria-selected', 'true');
    });
    expect(screen.getByRole('searchbox')).toHaveValue('alpha');
    expect(localStorage.getItem('sharpnote.homeScope')).toBeNull();

    await user.click(screen.getByRole('tab', { name: 'Shared with me' }));
    await waitFor(() => {
      expect(screen.getByTestId('location')).toHaveTextContent('/?tab=shared');
    });
    expect(screen.getByRole('searchbox')).toHaveValue('');
  });

  it('does not show actions for previous tab results while the next tab is loading', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    let finish!: (value: NotebookPage) => void;
    const pending = new Promise<NotebookPage>((resolve) => {
      finish = resolve;
    });
    vi.spyOn(notebookApi, 'list').mockImplementation((scope) =>
      scope === 'mine' ? Promise.resolve(pageWith('Mine result')) : pending,
    );

    const user = userEvent.setup();
    renderHome();
    await screen.findByText('Mine result');
    await user.click(screen.getByRole('tab', { name: 'Shared with me' }));
    expect(screen.queryByText('Mine result')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'More actions' })).not.toBeInTheDocument();
    finish(EMPTY_PAGE);
    await screen.findByText('No notebooks have been shared with you yet.');
  });

  it('refreshes a saved notebook without closing a newer draft', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    let finish!: (value: Notebook) => void;
    let saved = false;
    vi.spyOn(notebookApi, 'list').mockImplementation((scope) =>
      Promise.resolve(scope === 'mine' ? pageWith(saved ? 'Saved A' : 'Original') : EMPTY_PAGE),
    );
    vi.spyOn(notebookApi, 'update').mockImplementation(
      () =>
        new Promise((resolve) => {
          finish = resolve;
        }),
    );

    const user = userEvent.setup();
    renderHome();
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

  it('creates a notebook with title only, optional emoji icon, and custom slug under More options without visibility', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    const createSpy = vi.spyOn(notebookApi, 'create').mockResolvedValue({
      ...NOTEBOOK,
      id: '2',
      title: '学习笔记',
      icon: '📚',
      slug: 'nb-auto1234',
    });
    vi.spyOn(notebookApi, 'list').mockResolvedValue(EMPTY_PAGE);

    const user = userEvent.setup();
    renderHome();

    await user.click(await screen.findByRole('button', { name: 'New notebook' }));
    expect(screen.queryByText('Visibility')).not.toBeInTheDocument();
    expect(screen.queryByLabelText(/URL slug/i)).not.toBeVisible();

    await user.type(screen.getByLabelText('Title'), '学习笔记');
    await user.type(screen.getByLabelText('Emoji icon (optional)'), '📚');
    await user.click(screen.getByText('More options'));
    expect(screen.getByLabelText('URL slug (optional)')).toBeVisible();

    await user.click(screen.getByRole('button', { name: 'Create' }));

    await waitFor(() => {
      expect(createSpy).toHaveBeenCalledWith({
        title: '学习笔记',
        description: null,
        icon: '📚',
        slug: null,
      });
    });

    await waitFor(() => {
      expect(screen.getByTestId('location')).toHaveTextContent('/n/rio/nb-auto1234');
    });
  });

  it('warns before publishing and before trashing', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(notebookApi, 'list').mockResolvedValue(pageWith('Notes'));
    const changeVisibility = vi.spyOn(notebookApi, 'changeVisibility').mockResolvedValue(NOTEBOOK);
    const trash = vi.spyOn(notebookApi, 'trash').mockResolvedValue(undefined);
    const user = userEvent.setup();
    renderHome();

    await user.click(await screen.findByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Publish' }));
    expect(screen.getByText(/deletes any active access code or share link/i)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(changeVisibility).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Publish' }));
    await user.click(screen.getByRole('button', { name: 'Publish' }));
    expect(changeVisibility).toHaveBeenCalledWith(NOTEBOOK.id, 'public');

    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Move to trash' }));
    expect(screen.getByRole('alert')).toHaveTextContent(/None of those return on restore/i);
    await user.click(screen.getByRole('button', { name: 'Cancel' }));
    expect(trash).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Move to trash' }));
    await user.click(screen.getByRole('button', { name: 'Confirm' }));
    expect(trash).toHaveBeenCalledExactlyOnceWith(NOTEBOOK.id);
  });

  it('pins and unpins notebooks only in My notebooks', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    const pinSpy = vi.spyOn(notebookApi, 'setPin').mockResolvedValue(undefined);
    vi.spyOn(notebookApi, 'list').mockImplementation((scope) =>
      Promise.resolve(
        scope === 'mine'
          ? pageWith('Pinned Notes', { isPinned: true })
          : pageWith('Shared Notes', { ownerUserName: 'ada' }),
      ),
    );

    const user = userEvent.setup();
    renderHome();

    expect(await screen.findByText('Pinned Notes')).toBeInTheDocument();
    expect(screen.getByText('Pinned')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Unpin' }));
    await waitFor(() => {
      expect(pinSpy).toHaveBeenCalledWith(NOTEBOOK.id, false);
    });

    await user.click(screen.getByRole('tab', { name: 'Shared with me' }));
    expect(await screen.findByText('Shared Notes')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'More actions' }));
    const menu = screen.getByRole('menu');
    expect(within(menu).queryByRole('menuitem', { name: 'Pin' })).not.toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Unpin' })).not.toBeInTheDocument();
    expect(within(menu).getByRole('menuitem', { name: 'Leave' })).toBeInTheDocument();
    expect(within(menu).queryByRole('menuitem', { name: 'Edit' })).not.toBeInTheDocument();
  });

  it('does not link trashed notebooks and requires exact title confirmation to delete forever', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    const restoreSpy = vi.spyOn(notebookApi, 'restore').mockResolvedValue(NOTEBOOK);
    const deleteSpy = vi.spyOn(notebookApi, 'delete').mockResolvedValue(undefined);
    vi.spyOn(notebookApi, 'list').mockImplementation((scope) =>
      Promise.resolve(
        scope === 'trash'
          ? pageWith('Old Notes', { trashedAtUtc: '2026-01-05T00:00:00Z' })
          : EMPTY_PAGE,
      ),
    );

    const user = userEvent.setup();
    renderHome('/?tab=trash');

    expect(await screen.findByText('Old Notes')).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Old Notes' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Delete forever' }));
    const dialog = screen.getByRole('dialog');
    const confirmButton = within(dialog).getByRole('button', { name: 'Delete forever' });
    expect(confirmButton).toBeDisabled();

    const confirmInput = within(dialog).getByLabelText('Type the notebook title to confirm');
    await user.type(confirmInput, 'old notes');
    expect(confirmButton).toBeDisabled();

    await user.clear(confirmInput);
    await user.type(confirmInput, 'Old Notes');
    expect(confirmButton).toBeEnabled();
    await user.click(confirmButton);

    await waitFor(() => {
      expect(deleteSpy).toHaveBeenCalledExactlyOnceWith(NOTEBOOK.id);
    });

    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Restore' }));
    await waitFor(() => {
      expect(restoreSpy).toHaveBeenCalledExactlyOnceWith(NOTEBOOK.id);
    });
  });

  it('re-renders in the other language', async () => {
    vi.spyOn(globalThis, 'fetch').mockResolvedValue(jsonResponse(EMPTY_PAGE));

    renderHome();

    await waitFor(() => {
      expect(screen.getByText('No public notebooks yet.')).toBeInTheDocument();
    });

    const input = screen.getByRole('searchbox');
    expect(input).toHaveAttribute('placeholder', 'Filter notebooks…');

    act(() => {
      useI18nStore.getState().use('zh');
    });

    expect(input).toHaveAttribute('placeholder', '筛选笔记本…');
  });

  it('shows a skeleton status while loading and a clear-filter action when a filter is empty', async () => {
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
      expect(screen.getByText('No notebooks match your filter.')).toBeInTheDocument();
    });

    const clearButtons = screen.getAllByRole('button', { name: 'Clear filter' });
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

    await user.click(await screen.findByRole('button', { name: 'New notebook' }));

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.getByLabelText('Title')).toBeInTheDocument();
  });

  it('shows Share link & code only for private notebooks and supports card menu keyboard navigation', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    vi.spyOn(notebookApi, 'list').mockResolvedValue({
      ...EMPTY_PAGE,
      items: [
        summary({ id: 'nb-private', slug: 'secret-notes', title: 'Secret Notes', visibility: 'private' }),
        summary({ id: 'nb-public', slug: 'open-notes', title: 'Open Notes', visibility: 'public' }),
      ],
      totalCount: 2,
      totalPages: 1,
    });

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getByText('Secret Notes')).toBeInTheDocument();
    });

    const menuButtons = screen.getAllByRole('button', { name: 'More actions' });
    await user.click(menuButtons[0]!);

    let menu = screen.getByRole('menu');
    expect(within(menu).getByRole('menuitem', { name: 'Share link & code' })).toBeInTheDocument();

    const firstItem = within(menu).getByRole('menuitem', { name: 'Edit' });
    expect(firstItem).toHaveFocus();

    await user.keyboard('{End}');
    expect(within(menu).getByRole('menuitem', { name: 'Move to trash' })).toHaveFocus();

    await user.keyboard('{Escape}');
    expect(screen.queryByRole('menu')).not.toBeInTheDocument();

    await user.click(menuButtons[1]!);
    menu = screen.getByRole('menu');
    expect(within(menu).queryByRole('menuitem', { name: 'Share link & code' })).not.toBeInTheDocument();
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
          items: [summary({ ownerUserName: 'ada', ownerDisplayName: 'Ada', slug: 'ideas', title: 'Ideas', visibility: 'public' })],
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

  it('leaves a shared notebook after confirmation', async () => {
    useAuthStore.setState({ status: 'authenticated', user: SESSION.user, sessionId: SESSION.sessionId, error: null });
    let left = false;
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation((input, init) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      const method = (init?.method ?? 'GET').toUpperCase();
      if (url === '/api/notebooks/s-read/shares/leave' && method === 'POST') {
        left = true;
        return Promise.resolve(new Response(null, { status: 204 }));
      }
      if (url.startsWith('/api/notebooks/shared?')) {
        return Promise.resolve(
          jsonResponse({
            ...EMPTY_PAGE,
            items: left ? [] : [summary({ id: 's-read', ownerUserName: 'ada', ownerDisplayName: 'Ada', slug: 'read-doc', title: 'Read Doc' })],
            totalCount: left ? 0 : 1,
            totalPages: left ? 0 : 1,
          }),
        );
      }
      return Promise.resolve(jsonResponse(EMPTY_PAGE));
    });

    const client = createQueryClient();
    client.setQueryData(['notebook-by-url', SESSION.user.id, true, 'ada', 'read-doc', 0], { id: 's-read' });
    client.setQueryData(['pages', 's-read', 'tree', SESSION.user.id, 0], []);
    client.setQueryData(['pages', 's-read', 'blocks', 'p-1', 0], []);
    client.setQueryData(['notes-search', 's-read', 0, false, 'hello'], { items: [] });

    const user = userEvent.setup();
    renderHome('/?tab=shared', client);

    expect(await screen.findByText('Read Doc')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'More actions' }));
    await user.click(screen.getByRole('menuitem', { name: 'Leave' }));
    await user.click(screen.getByRole('button', { name: 'Confirm' }));

    await waitFor(() => expect(screen.queryByText('Read Doc')).not.toBeInTheDocument());
    expect(client.getQueryData(['notebook-by-url', SESSION.user.id, true, 'ada', 'read-doc', 0])).toBeUndefined();
    expect(client.getQueryData(['pages', 's-read', 'tree', SESSION.user.id, 0])).toBeUndefined();
    expect(client.getQueryData(['pages', 's-read', 'blocks', 'p-1', 0])).toBeUndefined();
    expect(client.getQueryData(['notes-search', 's-read', 0, false, 'hello'])).toBeUndefined();
    expect(fetchSpy).toHaveBeenCalledWith(
      '/api/notebooks/s-read/shares/leave',
      expect.objectContaining({ method: 'POST' }),
    );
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

    await user.click(screen.getAllByRole('button', { name: 'New notebook' })[0]!);
    const titleInput = screen.getByLabelText('Title');
    expect(titleInput).toHaveFocus();

    await user.keyboard('/');
    expect(search).not.toHaveFocus();
  });

  it('preserves the workspace filter and open modal when another tab rotates the same session refresh token', async () => {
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
    vi.spyOn(globalThis, 'fetch').mockImplementation((input) => {
      const url = typeof input === 'string' ? input : input instanceof URL ? input.href : input.url;
      if (url === '/api/auth/refresh') {
        return Promise.resolve(jsonResponse(SESSION));
      }
      return Promise.resolve(jsonResponse(EMPTY_PAGE));
    });

    const user = userEvent.setup();
    renderHome();

    await waitFor(() => {
      expect(screen.getAllByRole('tab')).toHaveLength(4);
    });

    const search = screen.getByRole('searchbox');
    await user.type(search, 'draft-search');
    await user.click(screen.getAllByRole('button', { name: 'New notebook' })[0]!);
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

    const menuButton = await screen.findByRole('button', { name: 'More actions' });
    const card = menuButton.closest('li')!;

    expect(card).not.toHaveClass('z-10');

    await user.click(menuButton);
    expect(card).toHaveClass('z-10');

    await user.keyboard('{Escape}');
    expect(card).not.toHaveClass('z-10');
  });
});
