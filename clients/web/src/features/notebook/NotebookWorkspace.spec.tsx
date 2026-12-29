import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { StrictMode } from 'react';
import { MemoryRouter, Route, Routes } from 'react-router';
import { aiApi } from '@core/ai/ai-api';
import { HttpError } from '@core/http/http-error';
import { resetI18nStoreForTest } from '@core/i18n/translator';
import { accessCodeStorage } from '@core/notebooks/access-code-storage';
import { notebookApi, type NotebookRead } from '@core/notebooks/notebook-api';
import { pageApi, type PageDetail, type PageTreeNode } from '@core/pages/page-api';
import { createQueryClient } from '@core/query/query-client';
import { NotebookWorkspace } from './NotebookWorkspace';

vi.mock('./editor/PageEditor', () => ({
  PageEditor: ({ emptyContentFallback }: { emptyContentFallback?: React.ReactNode }) => (
    <div>
      <textarea aria-label="Editor" />
      {emptyContentFallback}
    </div>
  ),
}));

const OWNER_NOTEBOOK: NotebookRead = {
  id: 'nb-1',
  ownerUserName: 'rio',
  ownerDisplayName: 'Rio',
  slug: 'notes',
  title: 'Engineering Notes',
  icon: '📘',
  description: 'Architecture and design docs',
  visibility: 'private',
  accessKind: 'owner',
  createdAtUtc: '2026-01-01T00:00:00Z',
  updatedAtUtc: '2026-01-02T00:00:00Z',
};

const TREE: PageTreeNode[] = [
  {
    id: 'p-1',
    parentId: null,
    title: 'Guides',
    icon: '📚',
    slug: 'guides',
    children: [
      {
        id: 'p-2',
        parentId: 'p-1',
        title: 'Getting Started',
        icon: null,
        slug: 'getting-started',
        children: [],
      },
    ],
  },
  {
    id: 'p-3',
    parentId: null,
    title: 'Roadmap',
    icon: null,
    slug: 'roadmap',
    children: [],
  },
];

const GUIDES_DETAIL: PageDetail = {
  id: 'p-1',
  notebookId: 'nb-1',
  parentId: null,
  title: 'Guides',
  icon: '📚',
  slug: 'guides',
  createdAtUtc: '2026-01-01T00:00:00Z',
  updatedAtUtc: '2026-01-02T00:00:00Z',
};

const GETTING_STARTED_DETAIL: PageDetail = {
  id: 'p-2',
  notebookId: 'nb-1',
  parentId: 'p-1',
  title: 'Getting Started',
  icon: null,
  slug: 'getting-started',
  createdAtUtc: '2026-01-01T00:00:00Z',
  updatedAtUtc: '2026-01-02T00:00:00Z',
};

const ROADMAP_DETAIL: PageDetail = {
  id: 'p-3',
  notebookId: 'nb-1',
  parentId: null,
  title: 'Roadmap',
  icon: null,
  slug: 'roadmap',
  createdAtUtc: '2026-01-01T00:00:00Z',
  updatedAtUtc: '2026-01-02T00:00:00Z',
};

function renderWorkspace(initialEntry = '/n/rio/notes', queryClient = createQueryClient()) {
  return render(
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={[initialEntry]}>
        <Routes>
          <Route path="/" element={<div>Home Route</div>} />
          <Route path="/n/:userName/:notebookSlug" element={<NotebookWorkspace />} />
          <Route path="/n/:userName/:notebookSlug/:pageSlug" element={<NotebookWorkspace />} />
        </Routes>
      </MemoryRouter>
    </QueryClientProvider>,
  );
}

describe('NotebookWorkspace', () => {
  beforeEach(() => {
    localStorage.clear();
    sessionStorage.clear();
    accessCodeStorage.clear('rio', 'notes');
    window.history.replaceState(null, '', '/');
    resetI18nStoreForTest();
    vi.spyOn(aiApi, 'listSessions').mockResolvedValue([]);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('opens a page and keeps the row actions separate from its link', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const getSpy = vi.spyOn(pageApi, 'get').mockImplementation((id) => {
      if (id === 'p-3') return Promise.resolve(ROADMAP_DETAIL);
      return Promise.resolve(GUIDES_DETAIL);
    });

    const user = userEvent.setup();
    renderWorkspace();

    const roadmap = await screen.findByRole('link', { name: 'Roadmap' });
    expect(screen.getByRole('button', { name: 'Page actions: Roadmap' }).closest('a')).toBeNull();
    await user.click(roadmap);

    await waitFor(() => {
      expect(getSpy).toHaveBeenCalledWith('p-3', null, expect.any(AbortSignal));
    });
    expect(await screen.findByRole('heading', { name: 'Roadmap' })).toBeInTheDocument();
  });

  it('edits and clears a page icon directly from the tree icon button without navigating', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const getSpy = vi.spyOn(pageApi, 'get').mockResolvedValue(GUIDES_DETAIL);
    const changeIconSpy = vi
      .spyOn(pageApi, 'changeIcon')
      .mockResolvedValueOnce({ ...ROADMAP_DETAIL, icon: '🚀' })
      .mockResolvedValueOnce({ ...ROADMAP_DETAIL, icon: null });

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes/guides');
    await screen.findByRole('heading', { name: 'Guides' });

    await user.click(screen.getByRole('button', { name: 'Set icon: Roadmap' }));
    const dialog = screen.getByRole('dialog', { name: 'Set icon' });
    expect(dialog).toBeInTheDocument();
    expect(getSpy).not.toHaveBeenCalledWith('p-3', expect.anything(), expect.anything());

    await user.click(screen.getAllByRole('button', { name: '🚀' })[0]!);
    await waitFor(() => {
      expect(changeIconSpy).toHaveBeenCalledWith('p-3', '🚀');
    });
    expect(screen.queryByRole('dialog', { name: 'Set icon' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Set icon: Roadmap' }));
    await user.click(screen.getByRole('button', { name: 'Clear icon' }));
    await waitFor(() => {
      expect(changeIconSpy).toHaveBeenCalledWith('p-3', null);
    });
  });

  it('shows a missing page without requesting an unresolved ID', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const get = vi.spyOn(pageApi, 'get');
    renderWorkspace('/n/rio/notes/missing');
    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument();
    expect(get).not.toHaveBeenCalled();
  });

  it('always opens the first page in pre-order regardless of legacy localStorage', async () => {
    localStorage.setItem('sharpnote.lastPage:rio/notes', 'roadmap');
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const getSpy = vi.spyOn(pageApi, 'get').mockResolvedValue(GUIDES_DETAIL);

    renderWorkspace('/n/rio/notes');
    await waitFor(() => {
      expect(getSpy).toHaveBeenCalledWith('p-1', null, expect.any(AbortSignal));
    });
    expect(await screen.findByRole('heading', { name: 'Guides' })).toBeInTheDocument();
    expect(screen.getByText('Subpages')).toBeInTheDocument();
  });

  it('creates a page inline in the tree without opening a dialog and navigates to it', async () => {
    const created: PageDetail = {
      id: 'p-4',
      notebookId: 'nb-1',
      parentId: null,
      title: 'Release Checklist',
      icon: null,
      slug: 'release-checklist',
      createdAtUtc: '2026-01-03T00:00:00Z',
      updatedAtUtc: '2026-01-03T00:00:00Z',
    };

    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree')
      .mockResolvedValueOnce(TREE)
      .mockResolvedValue([...TREE, { ...created, children: [] }]);
    const createSpy = vi.spyOn(pageApi, 'create').mockRejectedValueOnce(new Error('offline')).mockResolvedValue(created);
    vi.spyOn(pageApi, 'get').mockImplementation((id) =>
      Promise.resolve(id === 'p-4' ? created : GUIDES_DETAIL),
    );

    const user = userEvent.setup();
    renderWorkspace();

    await screen.findByRole('link', { name: 'Roadmap' });
    await user.click(screen.getByRole('button', { name: 'New page' }));
    expect(screen.queryByRole('dialog')).not.toBeInTheDocument();
    const input = screen.getByLabelText('Page title…');
    await user.type(input, 'Release Checklist{Enter}');
    await waitFor(() => expect(createSpy).toHaveBeenCalledTimes(1));
    expect(screen.getByLabelText('Page title…')).toHaveValue('Release Checklist');
    await user.click(input);
    await user.keyboard('{Enter}');
    await waitFor(() => expect(createSpy).toHaveBeenCalledTimes(2));

    await waitFor(() => {
      expect(createSpy).toHaveBeenCalledWith('nb-1', {
        title: 'Release Checklist',
        parentId: null,
        icon: null,
        slug: null,
      });
    });

    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Release Checklist' })).toBeInTheDocument();
    });
  });

  it('renames a page inline, keeps the editor mounted on slug change, and invalidates search', async () => {
    const updatedSlug = { ...ROADMAP_DETAIL, slug: 'plans' };
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    vi.spyOn(pageApi, 'get').mockResolvedValue(ROADMAP_DETAIL);
    const renameSpy = vi.spyOn(pageApi, 'changeTitle').mockResolvedValue({
      ...ROADMAP_DETAIL,
      title: 'Product Roadmap',
    });
    vi.spyOn(pageApi, 'changeSlug').mockResolvedValue(updatedSlug);
    const client = createQueryClient();
    const searchKey = ['notes-search', 'nb-1', 0, 'roadmap'];
    client.setQueryData(searchKey, { items: [] });

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes/roadmap', client);
    const editor = await screen.findByLabelText('Editor');

    await user.click(screen.getByRole('button', { name: 'Page actions: Roadmap' }));
    await user.click(screen.getByRole('menuitem', { name: 'Rename' }));
    const titleInput = screen.getByLabelText('Page title…');
    await user.clear(titleInput);
    await user.type(titleInput, 'Product Roadmap{Enter}');
    await waitFor(() => {
      expect(renameSpy).toHaveBeenCalledWith('p-3', 'Product Roadmap');
    });

    await user.click(screen.getByRole('button', { name: 'Page actions: Product Roadmap' }));
    await user.click(screen.getByRole('menuitem', { name: 'Change URL slug' }));
    const slugInput = screen.getByLabelText('URL slug');
    await user.clear(slugInput);
    await user.type(slugInput, 'plans');
    await user.click(screen.getByRole('button', { name: 'Save' }));

    await waitFor(() => expect(client.getQueryState(searchKey)?.isInvalidated).toBe(true));
    expect(editor).toBeInTheDocument();
    await waitFor(() =>
      expect(screen.getByRole('link', { name: 'Product Roadmap' })).toHaveAttribute(
        'href',
        '/n/rio/notes/plans',
      ),
    );
  });

  it('optimistically moves via drag-and-drop, blocks a second move while pending, and preserves unrelated title edits on rollback', async () => {
    let rejectMove!: (error: unknown) => void;
    const pendingMove = new Promise<PageDetail>((_resolve, reject) => {
      rejectMove = reject;
    });

    let serverTree: PageTreeNode[] = TREE;
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockImplementation(() => Promise.resolve(serverTree));
    vi.spyOn(pageApi, 'get').mockResolvedValue(GUIDES_DETAIL);
    const moveSpy = vi.spyOn(pageApi, 'move').mockReturnValue(pendingMove);
    const renameSpy = vi.spyOn(pageApi, 'changeTitle').mockImplementation((_id, title) => {
      serverTree = [
        serverTree[0]!,
        { ...serverTree[1]!, title },
      ];
      return Promise.resolve({ ...ROADMAP_DETAIL, title });
    });

    const user = userEvent.setup();
    renderWorkspace();
    await screen.findByRole('link', { name: 'Roadmap' });

    const sourceRow = document.querySelector<HTMLElement>('[data-page-id="p-3"]')!;
    const targetRow = document.querySelector<HTMLElement>('[data-page-id="p-1"]')!;
    vi.spyOn(targetRow, 'getBoundingClientRect').mockReturnValue({
      top: 0,
      bottom: 40,
      height: 40,
      left: 0,
      right: 200,
      width: 200,
      x: 0,
      y: 0,
      toJSON: () => ({}),
    });
    const dataTransfer = {
      effectAllowed: 'move',
      dropEffect: 'move',
      setData: vi.fn(),
      getData: vi.fn().mockReturnValue('p-3'),
    };

    fireEvent.dragStart(sourceRow, { dataTransfer });
    fireEvent.dragOver(targetRow, { clientY: 20, dataTransfer });
    fireEvent.drop(targetRow, { clientY: 20, dataTransfer });

    await waitFor(() => {
      expect(moveSpy).toHaveBeenCalledTimes(1);
    });
    expect(moveSpy).toHaveBeenCalledWith('p-3', { parentId: 'p-1', afterPageId: 'p-2' });

    // Rename Roadmap while move is pending
    await user.click(screen.getByRole('button', { name: 'Page actions: Roadmap' }));
    expect(screen.getByRole('menuitem', { name: 'Move to' })).toBeDisabled();
    await user.click(screen.getByRole('menuitem', { name: 'Rename' }));
    const input = screen.getByLabelText('Page title…');
    await user.clear(input);
    await user.type(input, 'Renamed Roadmap{Enter}');
    await waitFor(() => expect(renameSpy).toHaveBeenCalledWith('p-3', 'Renamed Roadmap'));

    // Reject move: placement rolls back, saved title stays intact
    rejectMove(new HttpError(409, 'Conflict', '/api/pages/p-3/move', { code: 'page_move_cycle' }));
    expect(await screen.findByText(/cannot be moved under itself/i)).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Renamed Roadmap' })).toBeInTheDocument();
  });

  it('trashes a leaf immediately, confirms branch trash using full unfiltered count, and handles stale permanent delete', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    vi.spyOn(pageApi, 'get').mockImplementation((id) =>
      Promise.resolve(id === 'p-3' ? ROADMAP_DETAIL : GUIDES_DETAIL),
    );
    const trashSpy = vi.spyOn(pageApi, 'trash').mockResolvedValue(undefined);
    vi.spyOn(pageApi, 'listTrash').mockResolvedValue({
      items: [
        {
          id: 'p-1',
          notebookId: 'nb-1',
          title: 'Guides',
          icon: '📚',
          slug: 'guides',
          descendantCount: 1,
          trashedAtUtc: '2026-01-04T00:00:00.123456Z',
        },
      ],
      page: 1,
      pageSize: 10,
      totalCount: 1,
      totalPages: 1,
    });
    const deleteSpy = vi
      .spyOn(pageApi, 'delete')
      .mockRejectedValueOnce(
        new HttpError(409, 'Conflict', '/api/pages/p-1', { code: 'page_trash_entry_changed' }),
      )
      .mockResolvedValueOnce(undefined);
    const restoreSpy = vi.spyOn(pageApi, 'restore').mockResolvedValue(GUIDES_DETAIL);

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes/roadmap');

    await screen.findByRole('link', { name: 'Roadmap' });

    // Leaf page trashes immediately with no confirmation dialog
    await user.click(screen.getByRole('button', { name: 'Page actions: Roadmap' }));
    await user.click(screen.getByRole('menuitem', { name: 'Move to trash' }));
    await waitFor(() => expect(trashSpy).toHaveBeenCalledWith('p-3'));

    // Filtering to hide child does NOT hide descendant count on branch trash confirm
    await user.type(screen.getByLabelText('Search pages…'), 'Guides');
    await user.click(screen.getByRole('button', { name: 'Page actions: Guides' }));
    await user.click(screen.getByRole('menuitem', { name: 'Move to trash' }));
    expect(await screen.findByText(/1 subpage to trash\?/i)).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Confirm' }));
    await waitFor(() => expect(trashSpy).toHaveBeenCalledWith('p-1'));

    // Open trash, test stale permanent delete conflict with exact timestamp
    await user.click(screen.getByRole('button', { name: 'Notebook menu' }));
    await user.click(screen.getByRole('menuitem', { name: 'Page trash' }));
    await screen.findByText(/1 subpage\b/i);
    await user.click(screen.getByRole('button', { name: 'Delete forever' }));
    await user.click(screen.getByRole('button', { name: 'Confirm' }));
    await waitFor(() =>
      expect(deleteSpy).toHaveBeenCalledWith('p-1', '2026-01-04T00:00:00.123456Z'),
    );
    expect(await screen.findByText(/trash entry has changed/i)).toBeInTheDocument();

    // Restore works immediately without dialog
    await user.click(screen.getByRole('button', { name: 'Restore' }));
    await waitFor(() => expect(restoreSpy).toHaveBeenCalledWith('p-1'));
  });

  it('hides write controls for shared notebooks (always read-only)', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue({
      ...OWNER_NOTEBOOK,
      accessKind: 'shared',
    });
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);

    renderWorkspace();
    expect(await screen.findByText('Read-only')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /New page/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Page trash' })).not.toBeInTheDocument();
  });

  it('unlocks a private notebook directly via getByUrl and keeps plaintext code out of query keys', async () => {
    const getByUrlSpy = vi
      .spyOn(notebookApi, 'getByUrl')
      .mockImplementation((_user, _slug, code) => {
        if (code === 'ABCDEFGHJKMNPQRS') {
          return Promise.resolve({
            ...OWNER_NOTEBOOK,
            accessKind: 'access-code',
          });
        }
        return Promise.reject(
          new HttpError(404, 'Not Found', '/api/notebooks/by-url/rio/notes', null),
        );
      });
    const treeSpy = vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const client = createQueryClient();

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes', client);

    expect(
      await screen.findByRole('heading', { name: 'Notebook unavailable' }),
    ).toBeInTheDocument();
    await user.type(screen.getByLabelText('Access code'), 'abcd-efgh-jkmn-pqrs');
    await user.click(screen.getByRole('button', { name: 'Open notebook' }));

    expect(await screen.findByText('Access code (read-only)')).toBeInTheDocument();
    expect(accessCodeStorage.get('rio', 'notes')).toBe('ABCDEFGHJKMNPQRS');
    expect(getByUrlSpy).toHaveBeenCalledWith('rio', 'notes', 'ABCDEFGHJKMNPQRS');
    expect(treeSpy).toHaveBeenCalledWith('nb-1', 'ABCDEFGHJKMNPQRS', expect.any(AbortSignal));
    expect(screen.queryByRole('button', { name: /New page/i })).not.toBeInTheDocument();

    const serializedKeys = JSON.stringify(
      client
        .getQueryCache()
        .getAll()
        .map((q) => q.queryKey),
    );
    expect(serializedKeys).not.toContain('ABCDEFGHJKMNPQRS');
    expect(serializedKeys).not.toContain('abcd-efgh-jkmn-pqrs');

    await user.click(screen.getByRole('button', { name: 'Forget code' }));
    expect(accessCodeStorage.get('rio', 'notes')).toBeNull();
    expect(
      await screen.findByRole('heading', { name: 'Notebook unavailable' }),
    ).toBeInTheDocument();
  });

  it('clears notebook-scoped block and search caches when forgetting an access code', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockImplementation((_u, _s, code) =>
      code === 'ABCDEFGHJKMNPQRS'
        ? Promise.resolve({
            ...OWNER_NOTEBOOK,
            accessKind: 'access-code',
          })
        : Promise.reject(
            new HttpError(404, 'Not Found', '/api/notebooks/by-url/rio/notes', null),
          ),
    );
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const client = createQueryClient();
    client.setQueryData(['pages', 'nb-1', 'blocks', 'p-2', 0], [{ id: 'b-1' }]);
    client.setQueryData(['notes-search', 'nb-1', 0, 'roadmap'], { items: [] });

    accessCodeStorage.set('rio', 'notes', 'ABCDEFGHJKMNPQRS');
    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes', client);

    expect(await screen.findByText('Access code (read-only)')).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'Forget code' }));

    expect(client.getQueryData(['pages', 'nb-1', 'blocks', 'p-2', 0])).toBeUndefined();
    expect(client.getQueryData(['notes-search', 'nb-1', 0, 'roadmap'])).toBeUndefined();
    expect(
      await screen.findByRole('heading', { name: 'Notebook unavailable' }),
    ).toBeInTheDocument();
  });

  it('retains a pending #code= candidate across transient network failures so Retry succeeds', async () => {
    let attempts = 0;
    const getByUrlSpy = vi.spyOn(notebookApi, 'getByUrl').mockImplementation((_u, _s, code) => {
      attempts += 1;
      if (attempts === 1) {
        return Promise.reject(new TypeError('Failed to fetch'));
      }
      if (code === 'ABCDEFGHJKMNPQRS') {
        return Promise.resolve({
          ...OWNER_NOTEBOOK,
          accessKind: 'access-code',
        });
      }
      return Promise.reject(
        new HttpError(404, 'Not Found', '/api/notebooks/by-url/rio/notes', null),
      );
    });
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);

    window.history.replaceState(null, '', '/n/rio/notes#code=ABCD-EFGH-JKMN-PQRS');
    const { captureAccessCodeFromLocation } = await import('@core/notebooks/access-code-storage');
    captureAccessCodeFromLocation();

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes');

    const retry = await screen.findByRole('button', { name: 'Retry' });
    await user.click(retry);

    expect(await screen.findByText('Access code (read-only)')).toBeInTheDocument();
    expect(getByUrlSpy).toHaveBeenCalledTimes(2);
    expect(getByUrlSpy).toHaveBeenLastCalledWith(
      'rio',
      'notes',
      'ABCDEFGHJKMNPQRS',
      expect.any(AbortSignal),
    );
    window.history.replaceState(null, '', '/');
  });

  it('preserves a pending #code= candidate when StrictMode aborts the first request', async () => {
    let calls = 0;
    vi.spyOn(notebookApi, 'getByUrl').mockImplementation((_u, _s, code) => {
      calls += 1;
      if (calls === 1) {
        return Promise.reject(new DOMException('Aborted', 'AbortError'));
      }
      if (code === 'ABCDEFGHJKMNPQRS') {
        return Promise.resolve({
          ...OWNER_NOTEBOOK,
          accessKind: 'access-code',
        });
      }
      return Promise.reject(
        new HttpError(404, 'Not Found', '/api/notebooks/by-url/rio/notes', null),
      );
    });
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);

    window.history.replaceState(null, '', '/n/rio/notes#code=ABCD-EFGH-JKMN-PQRS');
    const { captureAccessCodeFromLocation } = await import('@core/notebooks/access-code-storage');
    captureAccessCodeFromLocation();

    render(
      <StrictMode>
        <QueryClientProvider client={createQueryClient()}>
          <MemoryRouter initialEntries={['/n/rio/notes']}>
            <Routes>
              <Route path="/n/:userName/:notebookSlug" element={<NotebookWorkspace />} />
            </Routes>
          </MemoryRouter>
        </QueryClientProvider>
      </StrictMode>,
    );

    expect(await screen.findByText('Access code (read-only)')).toBeInTheDocument();
    expect(accessCodeStorage.get('rio', 'notes')).toBe('ABCDEFGHJKMNPQRS');
    window.history.replaceState(null, '', '/');
  });

  it('filters pages locally, restores manual expansion when cleared, and navigates pre-order including empty parents', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    vi.spyOn(pageApi, 'get').mockImplementation((id) => {
      if (id === 'p-1') return Promise.resolve(GUIDES_DETAIL);
      if (id === 'p-2') return Promise.resolve(GETTING_STARTED_DETAIL);
      return Promise.resolve(ROADMAP_DETAIL);
    });

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes/getting-started');

    expect(await screen.findByRole('heading', { name: 'Getting Started' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Previous page: Guides' })).toHaveAttribute(
      'href',
      '/n/rio/notes/guides',
    );
    expect(screen.getByRole('link', { name: 'Next page: Roadmap' })).toHaveAttribute(
      'href',
      '/n/rio/notes/roadmap',
    );

    await user.type(screen.getByLabelText('Search pages…'), 'Started');
    const matchedLink = screen.getByRole('link', { name: 'Getting Started' });
    expect(matchedLink.querySelector('mark')).toHaveTextContent('Started');
    expect(screen.queryByRole('link', { name: 'Roadmap' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Clear filter' }));
    expect(screen.getByRole('link', { name: 'Roadmap' })).toBeInTheDocument();

    await user.click(screen.getByRole('tab', { name: 'AI' }));
    expect(
      await screen.findByText('Ask about this page or search your accessible notes.'),
    ).toBeInTheDocument();
  });

  it('shows error and retry when refetching a cached page fails', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const getSpy = vi
      .spyOn(pageApi, 'get')
      .mockResolvedValueOnce(GUIDES_DETAIL)
      .mockRejectedValueOnce(new HttpError(500, 'Server Error', '/api/pages/p-1', null))
      .mockResolvedValueOnce(GUIDES_DETAIL);

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes/guides');

    expect(await screen.findByRole('heading', { name: 'Guides' })).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Refresh page' }));

    expect(await screen.findByRole('alert')).toBeInTheDocument();
    const retryButton = screen.getByRole('button', { name: 'Retry' });
    await user.click(retryButton);

    expect(await screen.findByRole('heading', { name: 'Guides' })).toBeInTheDocument();
    expect(getSpy).toHaveBeenCalledTimes(3);
  });
});
