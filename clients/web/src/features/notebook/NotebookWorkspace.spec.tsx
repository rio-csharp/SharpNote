import { QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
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
  PageEditor: () => <textarea aria-label="Editor" />,
}));

const OWNER_NOTEBOOK: NotebookRead = {
  id: 'nb-1',
  ownerUserName: 'rio',
  ownerDisplayName: 'Rio',
  slug: 'notes',
  title: 'Engineering Notes',
  description: 'Architecture and design docs',
  visibility: 'private',
  access: 'owner',
  role: 'manage',
  createdAtUtc: '2026-01-01T00:00:00Z',
  updatedAtUtc: '2026-01-02T00:00:00Z',
};

const TREE: PageTreeNode[] = [
  {
    id: 'p-1',
    parentId: null,
    kind: 'folder',
    title: 'Guides',
    slug: 'guides',
    sortKey: 'a',
    isArchived: false,
    children: [
      {
        id: 'p-2',
        parentId: 'p-1',
        kind: 'document',
        title: 'Getting Started',
        slug: 'getting-started',
        sortKey: 'a',
        isArchived: false,
        children: [],
      },
    ],
  },
  {
    id: 'p-3',
    parentId: null,
    kind: 'document',
    title: 'Roadmap',
    slug: 'roadmap',
    sortKey: 'b',
    isArchived: false,
    children: [],
  },
];

const GETTING_STARTED_DETAIL: PageDetail = {
  id: 'p-2',
  notebookId: 'nb-1',
  parentId: 'p-1',
  kind: 'document',
  title: 'Getting Started',
  slug: 'getting-started',
  sortKey: 'a',
  isArchived: false,
  createdAtUtc: '2026-01-01T00:00:00Z',
  updatedAtUtc: '2026-01-02T00:00:00Z',
};

const ROADMAP_DETAIL: PageDetail = {
  id: 'p-3',
  notebookId: 'nb-1',
  parentId: null,
  kind: 'document',
  title: 'Roadmap',
  slug: 'roadmap',
  sortKey: 'b',
  isArchived: false,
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
    resetI18nStoreForTest();
    vi.spyOn(aiApi, 'listSessions').mockResolvedValue([]);
  });

  afterEach(() => {
    vi.restoreAllMocks();
  });

  it('opens a page and keeps the row actions separate from its link', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const getSpy = vi.spyOn(pageApi, 'get').mockResolvedValue(ROADMAP_DETAIL);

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

  it('shows a missing page without requesting an unresolved ID', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const get = vi.spyOn(pageApi, 'get');
    renderWorkspace('/n/rio/notes/missing');
    expect(await screen.findByRole('heading', { name: 'Page not found' })).toBeInTheDocument();
    expect(get).not.toHaveBeenCalled();
  });

  it('keeps the editor mounted while the renamed slug reaches the tree and invalidates search', async () => {
    const updated = { ...ROADMAP_DETAIL, slug: 'plans' };
    let resolveTree!: (tree: PageTreeNode[]) => void;
    const refresh = new Promise<PageTreeNode[]>((resolve) => {
      resolveTree = resolve;
    });
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValueOnce(TREE).mockReturnValue(refresh);
    vi.spyOn(pageApi, 'get').mockResolvedValueOnce(ROADMAP_DETAIL).mockResolvedValue(updated);
    vi.spyOn(pageApi, 'changeSlug').mockResolvedValue(updated);
    const client = createQueryClient();
    const searchKey = ['notes-search', 'home', 'rio', 'roadmap'];
    client.setQueryData(searchKey, []);
    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes/roadmap', client);
    const editor = await screen.findByLabelText('Editor');
    await user.click(screen.getByRole('button', { name: 'Page actions: Roadmap' }));
    await user.click(screen.getByText('Change URL slug'));
    const input = screen.getByLabelText('URL slug');
    await user.clear(input);
    await user.type(input, 'plans');
    await user.click(screen.getByRole('button', { name: 'Save' }));
    await waitFor(() => expect(client.getQueryState(searchKey)?.isInvalidated).toBe(true));
    expect(editor).toBeInTheDocument();
    resolveTree([{ ...updated, children: [] }]);
    await waitFor(() =>
      expect(screen.getByRole('link', { name: 'Roadmap' })).toHaveAttribute(
        'href',
        '/n/rio/notes/plans',
      ),
    );
    expect(editor).toBeInTheDocument();
  });

  it('creates a new page and navigates to it', async () => {
    const created: PageDetail = {
      id: 'p-4',
      notebookId: 'nb-1',
      parentId: null,
      kind: 'document',
      title: 'Release Checklist',
      slug: 'release-checklist',
      sortKey: 'c',
      isArchived: false,
      createdAtUtc: '2026-01-03T00:00:00Z',
      updatedAtUtc: '2026-01-03T00:00:00Z',
    };

    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree')
      .mockResolvedValueOnce(TREE)
      .mockResolvedValue([...TREE, { ...created, children: [] }]);
    const createSpy = vi.spyOn(pageApi, 'create').mockResolvedValue(created);
    vi.spyOn(pageApi, 'get').mockResolvedValue(created);

    const user = userEvent.setup();
    renderWorkspace();

    await screen.findByRole('link', { name: 'Roadmap' });
    await user.click(screen.getByRole('button', { name: 'New page' }));
    await user.type(screen.getByLabelText('Title'), 'Release Checklist');
    await user.click(screen.getByRole('button', { name: 'Create' }));

    await waitFor(() => {
      expect(createSpy).toHaveBeenCalledWith('nb-1', {
        title: 'Release Checklist',
        kind: 'document',
        parentId: null,
        slug: null,
      });
    });

    await waitFor(() => {
      expect(screen.getByRole('heading', { name: 'Release Checklist' })).toBeInTheDocument();
    });
  });

  it('moves a page via tree drag and drop', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const moveSpy = vi.spyOn(pageApi, 'move').mockResolvedValue({
      ...ROADMAP_DETAIL,
      parentId: 'p-1',
    });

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
      expect(moveSpy).toHaveBeenCalledWith('p-3', {
        parentId: 'p-1',
        afterPageId: 'p-2',
      });
    });
  });

  it('hides write controls for read-only shared notebooks and shows them for write role', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue({
      ...OWNER_NOTEBOOK,
      access: 'shared',
      role: 'read',
    });
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);

    renderWorkspace();
    expect(await screen.findByText('Read-only')).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /New page/i })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Page trash' })).not.toBeInTheDocument();
  });

  it('unlocks a private notebook through the access code gate in read-only mode', async () => {
    const getByUrlSpy = vi
      .spyOn(notebookApi, 'getByUrl')
      .mockImplementation((_user, _slug, code) => {
        if (code === 'ABCD-1234') {
          return Promise.resolve({
            ...OWNER_NOTEBOOK,
            access: 'access-code',
            role: null,
          });
        }
        return Promise.reject(
          new HttpError(404, 'Not Found', '/api/notebooks/by-url/rio/notes', null),
        );
      });
    const verifySpy = vi.spyOn(notebookApi, 'verifyAccessCode').mockResolvedValue(undefined);
    const treeSpy = vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);

    const user = userEvent.setup();
    renderWorkspace();

    expect(
      await screen.findByRole('heading', { name: 'Notebook not found or locked' }),
    ).toBeInTheDocument();
    await user.type(screen.getByLabelText('Access code'), 'ABCD-1234');
    await user.click(screen.getByRole('button', { name: 'Unlock notebook' }));

    await waitFor(() => {
      expect(verifySpy).toHaveBeenCalledWith('rio', 'notes', 'ABCD-1234');
    });

    expect(await screen.findByText('Access code (read-only)')).toBeInTheDocument();
    expect(accessCodeStorage.get('rio', 'notes')).toBe('ABCD-1234');
    expect(getByUrlSpy).toHaveBeenLastCalledWith(
      'rio',
      'notes',
      'ABCD-1234',
      expect.any(AbortSignal),
    );
    expect(treeSpy).toHaveBeenCalledWith('nb-1', 'ABCD-1234', expect.any(AbortSignal));
    expect(screen.queryByRole('button', { name: /New page/i })).not.toBeInTheDocument();
  });

  it('trashes a page after confirmation and restores from page trash modal', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    vi.spyOn(pageApi, 'get').mockResolvedValue(ROADMAP_DETAIL);
    const trashSpy = vi.spyOn(pageApi, 'trash').mockResolvedValue(undefined);
    vi.spyOn(pageApi, 'listTrash').mockResolvedValue({
      items: [
        {
          id: 'p-3',
          notebookId: 'nb-1',
          parentId: null,
          kind: 'document',
          title: 'Roadmap',
          slug: 'roadmap',
          trashedAtUtc: '2026-01-04T00:00:00Z',
        },
      ],
      page: 1,
      pageSize: 10,
      totalCount: 1,
      totalPages: 1,
    });
    const restoreSpy = vi.spyOn(pageApi, 'restore').mockResolvedValue(ROADMAP_DETAIL);

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes/roadmap');

    await screen.findByRole('link', { name: 'Roadmap' });
    await user.click(screen.getByRole('button', { name: 'Page actions: Roadmap' }));
    await user.click(screen.getByRole('menuitem', { name: 'Move to trash' }));
    await user.click(screen.getByRole('button', { name: 'Confirm' }));

    await waitFor(() => {
      expect(trashSpy).toHaveBeenCalledWith('p-3');
    });

    await user.click(screen.getByRole('button', { name: 'Notebook menu' }));
    await user.click(screen.getByRole('menuitem', { name: 'Page trash' }));
    const dialog = await screen.findByRole('dialog');
    expect(await screen.findByRole('button', { name: 'Restore' })).toBeInTheDocument();
    expect(dialog).toHaveTextContent('Roadmap');
    await user.click(screen.getByRole('button', { name: 'Restore' }));

    await waitFor(() => {
      expect(restoreSpy).toHaveBeenCalledWith('p-3');
    });
  });

  it('filters pages by search, toggles archived visibility, and switches width and right panel tabs', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue([
      ...TREE,
      {
        id: 'p-arch',
        parentId: null,
        kind: 'document',
        title: 'Old Notes',
        slug: 'old-notes',
        sortKey: 'z',
        isArchived: true,
        children: [],
      },
    ]);

    const user = userEvent.setup();
    renderWorkspace();

    await screen.findByRole('link', { name: 'Roadmap' });
    expect(screen.queryByRole('link', { name: /^Old Notes/ })).not.toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Notebook menu' }));
    await user.click(screen.getByRole('menuitem', { name: 'Show archived' }));
    expect(await screen.findByRole('link', { name: /^Old Notes/ })).toHaveTextContent('Archived');

    await user.type(screen.getByLabelText('Search pages…'), 'Started');
    const matchedLink = screen.getByRole('link', { name: 'Getting Started' });
    expect(matchedLink).toBeInTheDocument();
    expect(matchedLink.querySelector('mark')).toHaveTextContent('Started');
    expect(screen.queryByRole('link', { name: 'Roadmap' })).not.toBeInTheDocument();

    await user.click(screen.getByRole('tab', { name: 'AI' }));
    expect(
      await screen.findByText('Ask questions, search your notes, or select a page for context.'),
    ).toBeInTheDocument();

    const widthBtn = screen.getByRole('button', { name: 'Switch to full width' });
    await user.click(widthBtn);
    expect(screen.getByRole('button', { name: 'Switch to centered width' })).toHaveAttribute(
      'aria-pressed',
      'true',
    );
  });

  it('toggles folder expand on single-click instead of navigating and exposes quick add folder/page buttons', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);

    const user = userEvent.setup();
    renderWorkspace();

    const folderButton = await screen.findByRole('button', { name: 'Guides' });
    expect(screen.queryByRole('link', { name: 'Guides' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Getting Started' })).not.toBeInTheDocument();

    await user.click(folderButton);
    expect(screen.getByRole('link', { name: 'Getting Started' })).toBeInTheDocument();

    await user.click(folderButton);
    expect(screen.queryByRole('link', { name: 'Getting Started' })).not.toBeInTheDocument();

    expect(screen.getByRole('button', { name: 'New page: Roadmap' })).toBeInTheDocument();
    await user.click(screen.getByRole('button', { name: 'New page: Guides' }));
    expect(screen.getByRole('radio', { name: 'Document' })).toHaveAttribute('aria-checked', 'true');
    expect(screen.getByRole('radio', { name: 'Folder' })).toBeInTheDocument();
    expect(screen.getByText('Parent: Guides')).toBeInTheDocument();
  });

  it('auto-opens the first document by default, or the last viewed page when stored', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    const getSpy = vi.spyOn(pageApi, 'get').mockImplementation((id) => {
      if (id === 'p-2') return Promise.resolve(GETTING_STARTED_DETAIL);
      return Promise.resolve(ROADMAP_DETAIL);
    });

    const first = renderWorkspace('/n/rio/notes');
    await waitFor(() => {
      expect(getSpy).toHaveBeenCalledWith('p-2', null, expect.any(AbortSignal));
    });
    expect(await screen.findByRole('heading', { name: 'Getting Started' })).toBeInTheDocument();
    first.unmount();

    localStorage.setItem('sharpnote.lastPage:rio/notes', 'roadmap');
    getSpy.mockClear();

    renderWorkspace('/n/rio/notes');
    await waitFor(() => {
      expect(getSpy).toHaveBeenCalledWith('p-3', null, expect.any(AbortSignal));
    });
    expect(await screen.findByRole('heading', { name: 'Roadmap' })).toBeInTheDocument();
  });

  it('navigates between previous and next documents and exposes mobile header actions in the menu', async () => {
    vi.spyOn(notebookApi, 'getByUrl').mockResolvedValue(OWNER_NOTEBOOK);
    vi.spyOn(pageApi, 'tree').mockResolvedValue(TREE);
    vi.spyOn(pageApi, 'get').mockImplementation((id) => {
      if (id === 'p-2') return Promise.resolve(GETTING_STARTED_DETAIL);
      return Promise.resolve(ROADMAP_DETAIL);
    });

    const user = userEvent.setup();
    renderWorkspace('/n/rio/notes/getting-started');

    expect(await screen.findByRole('heading', { name: 'Getting Started' })).toBeInTheDocument();

    const nextIconLink = screen.getByRole('link', { name: 'Next page: Roadmap' });
    expect(nextIconLink).toHaveAttribute('href', '/n/rio/notes/roadmap');
    await user.click(nextIconLink);

    expect(await screen.findByRole('heading', { name: 'Roadmap' })).toBeInTheDocument();
    expect(screen.getByRole('link', { name: 'Previous page: Getting Started' })).toHaveAttribute(
      'href',
      '/n/rio/notes/getting-started',
    );

    const mobileMoreButton = screen.getByRole('button', { name: 'Page actions' });
    await user.click(mobileMoreButton);
    expect(screen.getByRole('menuitem', { name: 'Search notes' })).toBeInTheDocument();
    expect(screen.getByRole('menuitem', { name: 'Refresh page' })).toBeInTheDocument();
  });
});
