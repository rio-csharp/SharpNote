import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useCallback, useEffect, useMemo, useState, type FormEvent, type MouseEvent as ReactMouseEvent } from 'react';
import { Link, useNavigate, useParams } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { HttpError } from '@core/http/http-error';
import { useTranslator } from '@core/i18n/translator';
import { accessCodeStorage } from '@core/notebooks/access-code-storage';
import { notebookApi } from '@core/notebooks/notebook-api';
import {
  MAX_DESCRIPTION,
  MAX_TITLE,
  NotebookFormModal,
} from '@core/notebooks/NotebookFormModal';
import { NotebookPanel } from '@core/notebooks/NotebookPanel';
import type { PanelMode } from '@core/notebooks/notebook-roles';
import {
  pageApi,
  type MovePageRequest,
  type PageKind,
  type PageTreeNode,
} from '@core/pages/page-api';
import { HeaderControls } from '@core/ui/HeaderControls';
import { Modal } from '@core/ui/Modal';
import { AccessCodeGate } from './AccessCodeGate';
import type { OutlineItem } from './editor/block-adapter';
import { PageEditor } from './editor/PageEditor';
import { PageFormModal, type PageModalState } from './PageFormModal';
import { PageTrashModal } from './PageTrashModal';
import { PageTree } from './PageTree';
import {
  collectParentIds,
  filterPageTree,
  findNodeBySlug,
  findPathById,
} from './page-tree-utils';
import { RightPanel } from './RightPanel';

const WIDTH_STORAGE_KEY = 'sharpnote.pageWidth';

function readStoredFullWidth(): boolean {
  try {
    return localStorage.getItem(WIDTH_STORAGE_KEY) === 'full';
  } catch {
    return false;
  }
}

function rememberFullWidth(fullWidth: boolean): void {
  try {
    localStorage.setItem(WIDTH_STORAGE_KEY, fullWidth ? 'full' : 'container');
  } catch {
    // Ignore storage errors in restricted contexts.
  }
}

export function NotebookWorkspace() {
  const { userName = '', notebookSlug = '', pageSlug } = useParams();
  const { sessionId, isAuthenticated } = useAuth();
  const workspaceKey = `${sessionId ?? (isAuthenticated ? 'auth' : 'guest')}:${userName}/${notebookSlug}`;

  return (
    <NotebookWorkspaceContent
      key={workspaceKey}
      userName={userName}
      notebookSlug={notebookSlug}
      pageSlug={pageSlug ?? null}
    />
  );
}

interface NotebookWorkspaceContentProps {
  userName: string;
  notebookSlug: string;
  pageSlug: string | null;
}

function NotebookWorkspaceContent({
  userName,
  notebookSlug,
  pageSlug,
}: NotebookWorkspaceContentProps) {
  const t = useTranslator();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { user, isAuthenticated } = useAuth();

  const [accessCode, setAccessCode] = useState<string | null>(() =>
    accessCodeStorage.get(userName, notebookSlug),
  );
  const [expandedIds, setExpandedIds] = useState<Set<string>>(() => new Set());
  const [autoExpandedForPageId, setAutoExpandedForPageId] = useState<string | null>(null);
  const [leftOpen, setLeftOpen] = useState(true);
  const [mobileSidebarOpen, setMobileSidebarOpen] = useState(false);
  const [rightOpen, setRightOpen] = useState(true);
  const [mobileRightOpen, setMobileRightOpen] = useState(false);
  const [fullWidth, setFullWidth] = useState(readStoredFullWidth);
  const [search, setSearch] = useState('');
  const [showArchived, setShowArchived] = useState(false);

  const [notebookMenuOpen, setNotebookMenuOpen] = useState(false);
  const [notebookPanelMode, setNotebookPanelMode] = useState<PanelMode | null>(null);
  const [notebookEditOpen, setNotebookEditOpen] = useState(false);
  const [notebookTitleDraft, setNotebookTitleDraft] = useState('');
  const [notebookDescDraft, setNotebookDescDraft] = useState('');
  const [notebookEditSubmitted, setNotebookEditSubmitted] = useState(false);
  const [confirmTrashNotebook, setConfirmTrashNotebook] = useState(false);

  const [modalState, setModalState] = useState<PageModalState | null>(null);
  const [trashOpen, setTrashOpen] = useState(false);
  const [trashConfirmNode, setTrashConfirmNode] = useState<PageTreeNode | null>(null);
  const [actionError, setActionError] = useState<unknown>(null);
  const [outlineState, setOutlineState] = useState<{
    pageId: string | null;
    items: OutlineItem[];
  }>({ pageId: null, items: [] });
  const [headerActionsSlot, setHeaderActionsSlot] = useState<HTMLDivElement | null>(null);
  const [editorDirty, setEditorDirty] = useState(false);
  const [pendingNavHref, setPendingNavHref] = useState<string | null>(null);

  const userId = user?.id ?? null;
  const baseUrl = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}`;

  const notebookQueryKey = [
    'notebook-by-url',
    userId,
    isAuthenticated,
    userName,
    notebookSlug,
    accessCode,
  ] as const;

  const notebookQuery = useQuery({
    queryKey: notebookQueryKey,
    queryFn: ({ signal }) => notebookApi.getByUrl(userName, notebookSlug, accessCode, signal),
    retry: false,
  });

  const notebook = notebookQuery.data ?? null;
  const notebookId = notebook?.id ?? null;
  const isOwner = notebook?.access === 'owner';
  const canWrite =
    notebook !== null &&
    (isOwner || notebook.role === 'write' || notebook.role === 'manage');
  const canManage = notebook !== null && (isOwner || notebook.role === 'manage');

  const treeQuery = useQuery({
    queryKey: ['pages', notebookId, 'tree', userId, accessCode],
    queryFn: ({ signal }) => pageApi.tree(notebookId!, accessCode, signal),
    enabled: notebookId !== null,
  });

  const tree = useMemo(() => treeQuery.data ?? [], [treeQuery.data]);
  const isSearching = search.trim().length > 0;

  const visibleTree = useMemo(
    () => filterPageTree(tree, { search, showArchived }),
    [tree, search, showArchived],
  );

  const activeTreeNode = useMemo(
    () => (pageSlug ? findNodeBySlug(tree, pageSlug) : null),
    [tree, pageSlug],
  );

  const pageQuery = useQuery({
    queryKey: ['pages', notebookId, 'by-url', pageSlug, userId, accessCode],
    queryFn: ({ signal }) =>
      pageApi.getByUrl(userName, notebookSlug, pageSlug!, accessCode, signal),
    enabled: notebookId !== null && pageSlug !== null,
    retry: false,
  });

  const activePage = pageQuery.data ?? null;

  const handleOutlineChange = useCallback(
    (items: OutlineItem[]) => {
      setOutlineState({ pageId: activePage?.id ?? null, items });
    },
    [activePage?.id],
  );

  const breadcrumbs = useMemo(
    () => (activePage ? findPathById(tree, activePage.id) : []),
    [tree, activePage],
  );

  useEffect(() => {
    if (!notebook) {
      return;
    }
    document.title = activePage
      ? `${activePage.title} · ${notebook.title} · SharpNote`
      : `${notebook.title} · SharpNote`;
  }, [notebook, activePage]);

  useEffect(() => {
    if (!notebookMenuOpen) {
      return;
    }

    const onDocumentClick = (event: MouseEvent) => {
      if (event.target instanceof Element && !event.target.closest('[data-notebook-menu]')) {
        setNotebookMenuOpen(false);
      }
    };

    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape') {
        setNotebookMenuOpen(false);
      }
    };

    document.addEventListener('click', onDocumentClick);
    document.addEventListener('keydown', onKeyDown);
    return () => {
      document.removeEventListener('click', onDocumentClick);
      document.removeEventListener('keydown', onKeyDown);
    };
  }, [notebookMenuOpen]);

  if (activePage && breadcrumbs.length > 1 && autoExpandedForPageId !== activePage.id) {
    setAutoExpandedForPageId(activePage.id);
    setExpandedIds((current) => {
      const next = new Set(current);
      for (const crumb of breadcrumbs.slice(0, -1)) {
        next.add(crumb.id);
      }
      return next;
    });
  }

  const effectiveExpandedIds = useMemo(() => {
    if (isSearching) {
      return collectParentIds(visibleTree);
    }
    return expandedIds;
  }, [expandedIds, isSearching, visibleTree]);

  function invalidatePages(): void {
    if (notebookId) {
      void queryClient.invalidateQueries({ queryKey: ['pages', notebookId] });
    }
  }

  function invalidateNotebook(): void {
    void queryClient.invalidateQueries({ queryKey: notebookQueryKey });
    void queryClient.invalidateQueries({ queryKey: ['notebooks'] });
  }

  const updateNotebookMutation = useMutation({
    mutationFn: (payload: { title: string; description: string | null }) =>
      notebookApi.update(notebookId!, payload),
    onSuccess: () => {
      setNotebookEditOpen(false);
      setActionError(null);
      invalidateNotebook();
    },
  });

  const visibilityMutation = useMutation({
    mutationFn: (visibility: 'public' | 'private') =>
      notebookApi.changeVisibility(notebookId!, visibility),
    onMutate: () => setActionError(null),
    onSuccess: () => invalidateNotebook(),
    onError: (error) => setActionError(error),
  });

  const trashNotebookMutation = useMutation({
    mutationFn: () => notebookApi.trash(notebookId!),
    onMutate: () => setActionError(null),
    onSuccess: () => {
      setConfirmTrashNotebook(false);
      void queryClient.invalidateQueries({ queryKey: ['notebooks'] });
      void navigate('/', { replace: true });
    },
    onError: (error) => {
      setConfirmTrashNotebook(false);
      setActionError(error);
    },
  });

  const createMutation = useMutation({
    mutationFn: (payload: {
      title: string;
      kind: PageKind;
      parentId: string | null;
      slug: string | null;
    }) =>
      pageApi.create(notebookId!, {
        title: payload.title,
        kind: payload.kind,
        parentId: payload.parentId,
        slug: payload.slug,
      }),
    onSuccess: (created) => {
      setExpandedIds((current) => {
        const next = new Set(current);
        if (created.parentId) {
          next.add(created.parentId);
        }
        if (created.kind === 'folder') {
          next.add(created.id);
        }
        return next;
      });
      setModalState(null);
      setActionError(null);
      invalidatePages();
      if (created.kind !== 'folder') {
        const target = `${baseUrl}/${encodeURIComponent(created.slug)}`;
        if (editorDirty) {
          setPendingNavHref(target);
        } else {
          void navigate(target);
        }
      }
    },
  });

  const editMutation = useMutation({
    mutationFn: (payload: { pageId: string; title: string; isArchived: boolean }) =>
      pageApi.update(payload.pageId, {
        title: payload.title,
        isArchived: payload.isArchived,
      }),
    onSuccess: () => {
      setModalState(null);
      setActionError(null);
      invalidatePages();
    },
    onError: (error) => {
      if (!modalState) {
        setActionError(error);
      }
    },
  });

  const slugMutation = useMutation({
    mutationFn: (payload: { pageId: string; slug: string }) =>
      pageApi.changeSlug(payload.pageId, payload.slug),
    onSuccess: (updated) => {
      const wasActive = activePage?.id === updated.id;
      setModalState(null);
      setActionError(null);
      invalidatePages();
      if (wasActive) {
        void navigate(`${baseUrl}/${encodeURIComponent(updated.slug)}`, { replace: true });
      }
    },
  });

  const moveMutation = useMutation({
    mutationFn: (payload: { pageId: string; move: MovePageRequest }) =>
      pageApi.move(payload.pageId, payload.move),
    onMutate: () => setActionError(null),
    onSuccess: (moved) => {
      if (moved.parentId) {
        setExpandedIds((current) => new Set(current).add(moved.parentId!));
      }
      invalidatePages();
    },
    onError: (error) => setActionError(error),
  });

  const trashMutation = useMutation({
    mutationFn: (pageId: string) => pageApi.trash(pageId),
    onMutate: () => setActionError(null),
    onSuccess: (_data, trashedId) => {
      const shouldLeavePage =
        activePage !== null &&
        (activePage.id === trashedId || breadcrumbs.some((crumb) => crumb.id === trashedId));
      setTrashConfirmNode(null);
      invalidatePages();
      if (shouldLeavePage) {
        void navigate(baseUrl, { replace: true });
      }
    },
    onError: (error) => {
      setTrashConfirmNode(null);
      setActionError(error);
    },
  });

  const mutationPending =
    createMutation.isPending ||
    editMutation.isPending ||
    slugMutation.isPending ||
    moveMutation.isPending ||
    trashMutation.isPending ||
    visibilityMutation.isPending ||
    trashNotebookMutation.isPending;

  const modalError =
    modalState?.mode === 'create'
      ? createMutation.error
      : modalState?.mode === 'edit'
        ? editMutation.error
        : modalState?.mode === 'slug'
          ? slugMutation.error
          : null;

  function openModal(next: PageModalState): void {
    createMutation.reset();
    editMutation.reset();
    slugMutation.reset();
    setModalState(next);
  }

  function openNotebookEdit(): void {
    if (!notebook) {
      return;
    }
    setNotebookMenuOpen(false);
    updateNotebookMutation.reset();
    setNotebookTitleDraft(notebook.title);
    setNotebookDescDraft(notebook.description ?? '');
    setNotebookEditSubmitted(false);
    setNotebookEditOpen(true);
  }

  function handleNotebookEditSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setNotebookEditSubmitted(true);
    const trimmedTitle = notebookTitleDraft.trim();
    const trimmedDesc = notebookDescDraft.trim();
    if (
      !trimmedTitle ||
      trimmedTitle.length > MAX_TITLE ||
      trimmedDesc.length > MAX_DESCRIPTION ||
      updateNotebookMutation.isPending
    ) {
      return;
    }
    updateNotebookMutation.mutate({
      title: trimmedTitle,
      description: trimmedDesc || null,
    });
  }

  function toggleExpand(id: string): void {
    setExpandedIds((current) => {
      const next = new Set(current);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  }

  function toggleFullWidth(): void {
    setFullWidth((current) => {
      const next = !current;
      rememberFullWidth(next);
      return next;
    });
  }

  function handleUnlocked(code: string): void {
    accessCodeStorage.set(userName, notebookSlug, code);
    setAccessCode(code);
  }

  function handleForgetCode(): void {
    accessCodeStorage.clear(userName, notebookSlug);
    setAccessCode(null);
  }

  const notebookNotFound =
    notebookQuery.isError &&
    notebookQuery.error instanceof HttpError &&
    notebookQuery.error.status === 404;

  if (notebookQuery.isPending) {
    return (
      <div className="flex h-dvh w-full flex-col">
        <header className="flex h-12 shrink-0 items-center justify-between gap-2 border-b border-ink/8 px-3 sm:px-5">
          <Link
            to="/"
            className="flex items-center gap-2 transition-opacity hover:opacity-85"
            aria-label="SharpNote"
          >
            <img src="/logo.svg" width={28} height={28} alt="" className="h-6 w-6" />
            <span className="text-sm font-semibold tracking-tight text-ink">SharpNote</span>
          </Link>
          <HeaderControls />
        </header>
        <div className="flex flex-1 items-center justify-center px-4">
          <p className="text-sm text-muted" role="status">
            {t('notebooks.loading')}
          </p>
        </div>
      </div>
    );
  }

  if (notebookNotFound) {
    return (
      <div className="flex min-h-dvh w-full flex-col">
        <header className="flex h-12 shrink-0 items-center justify-between gap-2 border-b border-ink/8 px-3 sm:px-5">
          <Link
            to="/"
            className="flex items-center gap-2 transition-opacity hover:opacity-85"
            aria-label="SharpNote"
          >
            <img src="/logo.svg" width={28} height={28} alt="" className="h-6 w-6" />
            <span className="text-sm font-semibold tracking-tight text-ink">SharpNote</span>
          </Link>
          <HeaderControls />
        </header>
        <AccessCodeGate
          userName={userName}
          notebookSlug={notebookSlug}
          onUnlocked={handleUnlocked}
        />
      </div>
    );
  }

  if (notebookQuery.isError || !notebook) {
    const failure = describeProblem(notebookQuery.error, t);
    return (
      <div className="flex min-h-dvh w-full flex-col">
        <header className="flex h-12 shrink-0 items-center justify-between gap-2 border-b border-ink/8 px-3 sm:px-5">
          <Link
            to="/"
            className="flex items-center gap-2 transition-opacity hover:opacity-85"
            aria-label="SharpNote"
          >
            <img src="/logo.svg" width={28} height={28} alt="" className="h-6 w-6" />
            <span className="text-sm font-semibold tracking-tight text-ink">SharpNote</span>
          </Link>
          <HeaderControls />
        </header>
        <div className="mx-auto flex w-full max-w-md flex-1 flex-col items-center justify-center gap-3 px-4 py-16 text-center">
          <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
            {failure.message}
          </p>
          <div className="flex items-center gap-2">
            <button
              className="btn btn--tonal"
              type="button"
              onClick={() => void notebookQuery.refetch()}
            >
              {t('notebooks.retry')}
            </button>
            <Link className="btn btn--text" to="/">
              {t('pages.backToNotebooks')}
            </Link>
          </div>
        </div>
      </div>
    );
  }

  const actionFailure = actionError ? describeProblem(actionError, t) : null;
  const pageNotFound =
    pageSlug !== null &&
    pageQuery.isError &&
    pageQuery.error instanceof HttpError &&
    pageQuery.error.status === 404;

  const sidebarContent = (
    <div className="flex h-full flex-col">
      <div className="flex h-12 shrink-0 items-center gap-1 border-b border-ink/8 px-2">
        <Link
          to="/"
          className="btn btn--icon h-8 w-8 shrink-0"
          aria-label={t('pages.backToNotebooks')}
          title={t('pages.backToNotebooks')}
        >
          <svg
            className="h-4 w-4"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth={2}
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
          >
            <path d="m15 18-6-6 6-6" />
          </svg>
        </Link>

        <Link
          to={baseUrl}
          onClick={() => setMobileSidebarOpen(false)}
          title={notebook.title}
          className="min-w-0 flex-1 truncate text-sm font-semibold tracking-tight text-ink transition-colors hover:text-primary"
        >
          {notebook.title}
        </Link>

        <div data-notebook-menu className="relative shrink-0">
          <button
            type="button"
            className="btn btn--icon h-8 w-8"
            aria-haspopup="menu"
            aria-expanded={notebookMenuOpen}
            aria-label={t('pages.notebookMenu')}
            disabled={mutationPending}
            onClick={() => setNotebookMenuOpen((open) => !open)}
          >
            <svg className="h-4.5 w-4.5" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
              <circle cx="5" cy="12" r="1.7" />
              <circle cx="12" cy="12" r="1.7" />
              <circle cx="19" cy="12" r="1.7" />
            </svg>
          </button>

          {notebookMenuOpen && (
            <div
              className="menu-pop absolute top-full right-0 z-30 mt-1 flex min-w-48 flex-col overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md"
              role="menu"
            >
              {canWrite && (
                <>
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setNotebookMenuOpen(false);
                      openModal({
                        mode: 'create',
                        parentId: null,
                        parentTitle: null,
                        initialKind: 'document',
                      });
                    }}
                  >
                    {t('pages.newPage')}
                  </button>
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setNotebookMenuOpen(false);
                      openModal({
                        mode: 'create',
                        parentId: null,
                        parentTitle: null,
                        initialKind: 'folder',
                      });
                    }}
                  >
                    {t('pages.newFolder')}
                  </button>
                </>
              )}

              <button
                className="btn btn--text w-full justify-start"
                type="button"
                role="menuitem"
                onClick={() => {
                  setNotebookMenuOpen(false);
                  setShowArchived((current) => !current);
                }}
              >
                {showArchived ? t('pages.hideArchived') : t('pages.showArchived')}
              </button>

              {canWrite && (
                <button
                  className="btn btn--text w-full justify-start"
                  type="button"
                  role="menuitem"
                  onClick={() => {
                    setNotebookMenuOpen(false);
                    setTrashOpen(true);
                  }}
                >
                  {t('pages.trashList')}
                </button>
              )}

              {canWrite && (
                <>
                  <div className="my-1 border-t border-ink/8" role="separator" />
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={openNotebookEdit}
                  >
                    {t('notebooks.edit')}
                  </button>
                </>
              )}

              {canManage && (
                <>
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setNotebookMenuOpen(false);
                      setNotebookPanelMode('slug');
                    }}
                  >
                    {t('notebooks.changeSlug')}
                  </button>
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setNotebookMenuOpen(false);
                      setNotebookPanelMode('share');
                    }}
                  >
                    {t('notebooks.sharing')}
                  </button>
                  {notebook.visibility === 'private' && (
                    <button
                      className="btn btn--text w-full justify-start"
                      type="button"
                      role="menuitem"
                      onClick={() => {
                        setNotebookMenuOpen(false);
                        setNotebookPanelMode('code');
                      }}
                    >
                      {t('notebooks.accessCode')}
                    </button>
                  )}
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      setNotebookMenuOpen(false);
                      visibilityMutation.mutate(
                        notebook.visibility === 'public' ? 'private' : 'public',
                      );
                    }}
                  >
                    {t(
                      notebook.visibility === 'public'
                        ? 'notebooks.makePrivate'
                        : 'notebooks.makePublic',
                    )}
                  </button>
                </>
              )}

              {isOwner && (
                <button
                  className="btn btn--text w-full justify-start text-error"
                  type="button"
                  role="menuitem"
                  onClick={() => {
                    setNotebookMenuOpen(false);
                    setConfirmTrashNotebook(true);
                  }}
                >
                  {t('notebooks.trash')}
                </button>
              )}
            </div>
          )}
        </div>

        <button
          type="button"
          className="btn btn--icon h-8 w-8 shrink-0 lg:hidden"
          aria-label={t('pages.closeSidebar')}
          onClick={() => setMobileSidebarOpen(false)}
        >
          <svg
            className="h-4 w-4"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth={2}
            strokeLinecap="round"
            aria-hidden="true"
          >
            <path d="M18 6 6 18M6 6l12 12" />
          </svg>
        </button>
      </div>

      <div className="flex flex-col gap-2 border-b border-ink/8 px-2.5 py-2.5">
        <div className="flex items-center gap-1.5">
          <label className="flex min-w-0 flex-1 items-center gap-1.5 rounded-xl border border-line-strong/40 bg-ink/3 px-2.5 py-1.5 text-xs transition-colors focus-within:border-primary focus-within:bg-card">
            <svg
              className="h-3.5 w-3.5 shrink-0 text-muted"
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              strokeWidth={2}
              strokeLinecap="round"
              aria-hidden="true"
            >
              <circle cx="11" cy="11" r="7" />
              <path d="m20 20-3.5-3.5" />
            </svg>
            <input
              type="search"
              value={search}
              onChange={(event) => setSearch(event.target.value)}
              placeholder={t('pages.searchPlaceholder')}
              aria-label={t('pages.searchPlaceholder')}
              className="min-w-0 flex-1 appearance-none bg-transparent text-xs text-ink outline-none placeholder:text-muted [&::-webkit-search-cancel-button]:appearance-none"
            />
            {search && (
              <button
                type="button"
                className="shrink-0 cursor-pointer rounded-full p-0.5 text-muted hover:text-ink"
                aria-label={t('home.searchClear')}
                onClick={() => setSearch('')}
              >
                <svg
                  className="h-3 w-3"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth={2.2}
                  strokeLinecap="round"
                  aria-hidden="true"
                >
                  <path d="M18 6 6 18M6 6l12 12" />
                </svg>
              </button>
            )}
          </label>

          {canWrite && (
            <button
              type="button"
              className="btn btn--icon h-7.5 w-7.5 shrink-0 rounded-xl border border-line-strong/40 bg-ink/3"
              aria-label={t('pages.newPage')}
              title={t('pages.newPage')}
              disabled={mutationPending}
              onClick={() =>
                openModal({
                  mode: 'create',
                  parentId: null,
                  parentTitle: null,
                  initialKind: 'document',
                })
              }
            >
              <svg
                className="h-4 w-4"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={2}
                strokeLinecap="round"
                aria-hidden="true"
              >
                <path d="M12 5v14M5 12h14" />
              </svg>
            </button>
          )}
        </div>

        {!canWrite && (
          <div className="flex flex-wrap items-center gap-1.5 px-0.5">
            <span className="rounded-full bg-ink/8 px-2 py-0.5 text-[0.6875rem] font-medium text-muted">
              {notebook.access === 'access-code'
                ? t('pages.accessViaCode')
                : t('pages.accessReadOnly')}
            </span>
            {notebook.access === 'access-code' && (
              <button
                type="button"
                className="text-[0.6875rem] font-medium text-primary hover:underline"
                onClick={handleForgetCode}
              >
                {t('pages.forgetCode')}
              </button>
            )}
          </div>
        )}
      </div>

      <div className="flex min-h-0 flex-1 flex-col overflow-y-auto px-2 py-2">
        {treeQuery.isPending && tree.length === 0 ? (
          <p className="px-2 py-4 text-xs text-muted">{t('notebooks.loading')}</p>
        ) : treeQuery.isError ? (
          <div className="flex flex-col gap-2 px-2 py-3">
            <p className="text-xs text-error" role="alert">
              {describeProblem(treeQuery.error, t).message}
            </p>
            <button
              className="btn btn--tonal self-start text-xs"
              type="button"
              onClick={() => void treeQuery.refetch()}
            >
              {t('notebooks.retry')}
            </button>
          </div>
        ) : tree.length === 0 ? (
          <div className="px-2 py-6 text-center">
            <p className="text-sm text-muted">{t('pages.emptyTree')}</p>
            {canWrite && <p className="mt-1 text-xs text-muted">{t('pages.emptyTreeHint')}</p>}
          </div>
        ) : visibleTree.length === 0 ? (
          <p className="px-2 py-6 text-center text-xs text-muted">
            {isSearching ? t('pages.searchEmpty') : t('pages.emptyTree')}
          </p>
        ) : (
          <PageTree
            nodes={visibleTree}
            userName={userName}
            notebookSlug={notebookSlug}
            activePageId={activePage?.id ?? activeTreeNode?.id ?? null}
            expandedIds={effectiveExpandedIds}
            canWrite={canWrite}
            allowDrag={!isSearching}
            highlightQuery={search}
            busy={mutationPending}
            onToggleExpand={toggleExpand}
            onSelectPage={() => setMobileSidebarOpen(false)}
            onCreateChild={(node, kind) =>
              openModal({
                mode: 'create',
                parentId: node.id,
                parentTitle: node.title,
                initialKind: kind,
              })
            }
            onEdit={(node) =>
              openModal({
                mode: 'edit',
                pageId: node.id,
                title: node.title,
                isArchived: node.isArchived,
              })
            }
            onChangeSlug={(node) =>
              openModal({
                mode: 'slug',
                pageId: node.id,
                title: node.title,
                slug: node.slug,
              })
            }
            onToggleArchive={(node) =>
              editMutation.mutate({
                pageId: node.id,
                title: node.title,
                isArchived: !node.isArchived,
              })
            }
            onTrash={(node) => setTrashConfirmNode(node)}
            onMove={(pageId, move) => moveMutation.mutate({ pageId, move })}
          />
        )}
      </div>

      <div className="shrink-0 border-t border-ink/8 px-2 py-2">
        <HeaderControls variant="sidebar" />
      </div>
    </div>
  );

  const visibleOutline =
    activePage?.kind === 'document' && outlineState.pageId === activePage.id
      ? outlineState.items
      : [];

  function handleSelectOutline(item: OutlineItem): void {
    const pmDom = document.querySelector('.sn-editor .ProseMirror');
    pmDom?.dispatchEvent(new CustomEvent('sharpnote:reveal-heading'));
    window.requestAnimationFrame(() => {
      const target = document.querySelector(`[data-block-id="${CSS.escape(item.id)}"]`);
      target?.scrollIntoView({ behavior: 'smooth', block: 'start' });
    });
  }

  function handleWorkspaceClickCapture(event: ReactMouseEvent<HTMLDivElement>): void {
    if (!editorDirty) return;
    if (event.metaKey || event.ctrlKey || event.shiftKey || event.altKey || event.button !== 0) {
      return;
    }
    if (!(event.target instanceof Element)) return;
    const anchor = event.target.closest('a[href]');
    if (!anchor || anchor.closest('.sn-editor')) return;
    const href = anchor.getAttribute('href');
    if (!href || href.startsWith('http://') || href.startsWith('https://') || href.startsWith('#')) {
      return;
    }
    if (href === window.location.pathname + window.location.search) return;
    event.preventDefault();
    event.stopPropagation();
    setPendingNavHref(href);
  }

  return (
    <div
      className="flex h-dvh w-full overflow-hidden"
      onClickCapture={handleWorkspaceClickCapture}
    >
      {leftOpen && (
        <aside
          aria-label={t('pages.sidebar')}
          className="hidden w-64 shrink-0 flex-col border-r border-line-strong/30 bg-card/65 backdrop-blur-md lg:flex xl:w-72"
        >
          {sidebarContent}
        </aside>
      )}

      {mobileSidebarOpen && (
        <div className="fixed inset-0 z-40 flex lg:hidden">
          <button
            type="button"
            aria-label={t('pages.closeSidebar')}
            className="fixed inset-0 bg-black/40 backdrop-blur-xs"
            onClick={() => setMobileSidebarOpen(false)}
          />
          <aside
            aria-label={t('pages.sidebar')}
            className="relative z-10 flex w-72 max-w-[85vw] flex-col bg-elevated shadow-xl"
          >
            {sidebarContent}
          </aside>
        </div>
      )}

      <div className="flex min-w-0 flex-1 flex-col overflow-hidden bg-surface/45 backdrop-blur-xs">
        <header className="relative z-20 grid h-12 shrink-0 grid-cols-[1fr_auto_1fr] items-center gap-2 border-b border-ink/8 px-3 sm:px-4">
          <div className="flex min-w-0 items-center justify-start gap-1.5 overflow-hidden">
            <button
              type="button"
              className="btn btn--icon h-8 w-8 shrink-0 lg:hidden"
              aria-label={t('pages.openSidebar')}
              onClick={() => setMobileSidebarOpen(true)}
            >
              <svg
                className="h-4.5 w-4.5"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.8}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <rect x="3" y="4" width="18" height="16" rx="2" />
                <path d="M9 4v16" />
              </svg>
            </button>

            <button
              type="button"
              className="btn btn--icon hidden h-8 w-8 shrink-0 lg:inline-flex"
              aria-label={t('pages.toggleLeftSidebar')}
              aria-pressed={leftOpen}
              title={t('pages.toggleLeftSidebar')}
              onClick={() => setLeftOpen((open) => !open)}
            >
              <svg
                className="h-4.5 w-4.5"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.8}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <rect x="3" y="4" width="18" height="16" rx="2" />
                <path d="M9 4v16" />
              </svg>
            </button>

            {activePage && (
              <nav
                aria-label="Breadcrumb"
                className="hidden min-w-0 items-center gap-1.5 overflow-hidden text-xs text-muted sm:flex"
              >
                <Link
                  to={baseUrl}
                  className="max-w-36 truncate transition-colors hover:text-ink"
                >
                  {notebook.title}
                </Link>
                {breadcrumbs.slice(0, -1).map((crumb) => (
                  <span key={crumb.id} className="flex min-w-0 items-center gap-1.5">
                    <span aria-hidden="true">/</span>
                    <Link
                      to={`${baseUrl}/${encodeURIComponent(crumb.slug)}`}
                      className="max-w-32 truncate transition-colors hover:text-ink"
                    >
                      {crumb.title}
                    </Link>
                  </span>
                ))}
              </nav>
            )}
          </div>

          <div className="flex min-w-0 max-w-full items-center justify-center gap-2 overflow-hidden">
            <h1
              className="truncate text-sm font-medium text-ink"
              title={activePage ? activePage.title : notebook.title}
            >
              {activePage ? activePage.title : notebook.title}
            </h1>
            {activePage?.isArchived && (
              <span className="shrink-0 rounded-full bg-ink/8 px-2 py-0.5 text-[0.6875rem] font-medium text-muted">
                {t('editor.archivedReadOnly')}
              </span>
            )}
          </div>

          <div className="flex shrink-0 items-center justify-end gap-1">
            <div ref={setHeaderActionsSlot} className="flex items-center gap-1" />
            <button
              type="button"
              className="btn btn--icon h-8 w-8"
              aria-label={fullWidth ? t('pages.widthContainer') : t('pages.widthFull')}
              aria-pressed={fullWidth}
              title={fullWidth ? t('pages.widthContainer') : t('pages.widthFull')}
              onClick={toggleFullWidth}
            >
              {fullWidth ? (
                <svg
                  className="h-4.5 w-4.5"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth={1.8}
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  aria-hidden="true"
                >
                  <path d="M4 12h6m0 0-2.5-2.5M10 12l-2.5 2.5M20 12h-6m0 0 2.5-2.5M14 12l2.5 2.5" />
                </svg>
              ) : (
                <svg
                  className="h-4.5 w-4.5"
                  viewBox="0 0 24 24"
                  fill="none"
                  stroke="currentColor"
                  strokeWidth={1.8}
                  strokeLinecap="round"
                  strokeLinejoin="round"
                  aria-hidden="true"
                >
                  <path d="M10 12H4m0 0 2.5-2.5M4 12l2.5 2.5M14 12h6m0 0-2.5-2.5M20 12l-2.5 2.5" />
                </svg>
              )}
            </button>

            <button
              type="button"
              className="btn btn--icon h-8 w-8 md:hidden"
              aria-label={t('pages.toggleRightPanel')}
              aria-pressed={mobileRightOpen}
              title={t('pages.toggleRightPanel')}
              onClick={() => setMobileRightOpen(true)}
            >
              <svg
                className="h-4.5 w-4.5"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.8}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <rect x="3" y="4" width="18" height="16" rx="2" />
                <path d="M15 4v16" />
              </svg>
            </button>

            <button
              type="button"
              className="btn btn--icon hidden h-8 w-8 md:inline-flex"
              aria-label={t('pages.toggleRightPanel')}
              aria-pressed={rightOpen}
              title={t('pages.toggleRightPanel')}
              onClick={() => setRightOpen((open) => !open)}
            >
              <svg
                className="h-4.5 w-4.5"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.8}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <rect x="3" y="4" width="18" height="16" rx="2" />
                <path d="M15 4v16" />
              </svg>
            </button>
          </div>
        </header>

        <section className="flex min-h-0 flex-1 flex-col gap-4 overflow-y-auto px-5 py-6 sm:px-10 sm:py-8">
          {actionFailure && (
            <p
              className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
              role="alert"
            >
              {actionFailure.message}
            </p>
          )}

          {pageSlug === null ? (
            <div className={`mx-auto w-full flex-1 ${fullWidth ? '' : 'max-w-3xl'}`} />
          ) : pageQuery.isPending ? (
            <div className="flex flex-1 items-center justify-center py-12">
              <p className="text-sm text-muted" role="status">
                {t('notebooks.loading')}
              </p>
            </div>
          ) : pageNotFound ? (
            <div className="mx-auto flex max-w-md flex-1 flex-col items-center justify-center gap-3 py-12 text-center">
              <h1 className="text-lg font-semibold text-ink">{t('pages.notFoundTitle')}</h1>
              <p className="text-sm text-muted">{t('pages.notFoundBody')}</p>
              <Link className="btn btn--tonal mt-1" to={baseUrl}>
                {t('pages.backToOverview')}
              </Link>
            </div>
          ) : pageQuery.isError || !activePage ? (
            <div className="flex flex-col items-center gap-3 py-12 text-center">
              <p
                className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
                role="alert"
              >
                {describeProblem(pageQuery.error, t).message}
              </p>
              <button
                className="btn btn--tonal"
                type="button"
                onClick={() => void pageQuery.refetch()}
              >
                {t('notebooks.retry')}
              </button>
            </div>
          ) : (
            <div className={`mx-auto w-full flex-1 ${fullWidth ? '' : 'max-w-3xl'}`}>
              {activePage.kind === 'document' && (
                <PageEditor
                  key={activePage.id}
                  page={activePage}
                  accessCode={accessCode}
                  canWrite={canWrite}
                  headerActionsSlot={headerActionsSlot}
                  onPageUpdated={invalidatePages}
                  onOutlineChange={handleOutlineChange}
                  onDirtyChange={setEditorDirty}
                />
              )}
            </div>
          )}
        </section>
      </div>

      {rightOpen && (
        <aside
          aria-label={t('pages.toggleRightPanel')}
          className="hidden w-64 shrink-0 flex-col border-l border-line-strong/30 bg-card/65 backdrop-blur-md md:flex xl:w-72"
        >
          <RightPanel
            userName={userName}
            notebookSlug={notebookSlug}
            activePage={activePage}
            activeTreeNode={activeTreeNode}
            outline={visibleOutline}
            onSelectOutline={handleSelectOutline}
          />
        </aside>
      )}

      {mobileRightOpen && (
        <div className="fixed inset-0 z-40 flex justify-end md:hidden">
          <button
            type="button"
            aria-label={t('notebooks.close')}
            className="fixed inset-0 bg-black/40 backdrop-blur-xs"
            onClick={() => setMobileRightOpen(false)}
          />
          <aside
            aria-label={t('pages.toggleRightPanel')}
            className="relative z-10 flex w-72 max-w-[85vw] flex-col bg-elevated shadow-xl"
          >
            <RightPanel
              userName={userName}
              notebookSlug={notebookSlug}
              activePage={activePage}
              activeTreeNode={activeTreeNode}
              outline={visibleOutline}
              onSelectOutline={handleSelectOutline}
              onClose={() => setMobileRightOpen(false)}
            />
          </aside>
        </div>
      )}

      {pendingNavHref && (
        <Modal title={t('editor.unsavedTitle')} onClose={() => setPendingNavHref(null)}>
          <div className="flex flex-col gap-4">
            <p className="text-sm text-muted">{t('editor.unsavedBody')}</p>
            <div className="flex justify-end gap-2">
              <button
                type="button"
                className="btn btn--text"
                onClick={() => setPendingNavHref(null)}
              >
                {t('editor.keepEditing')}
              </button>
              <button
                type="button"
                className="btn btn--filled"
                onClick={() => {
                  const target = pendingNavHref;
                  setPendingNavHref(null);
                  setEditorDirty(false);
                  void navigate(target);
                }}
              >
                {t('editor.discard')}
              </button>
            </div>
          </div>
        </Modal>
      )}

      {modalState && (
        <PageFormModal
          key={`${modalState.mode}-${modalState.mode === 'create' ? (modalState.parentId ?? 'root') : modalState.pageId}`}
          state={modalState}
          pending={createMutation.isPending || editMutation.isPending || slugMutation.isPending}
          error={modalError}
          onCreate={(payload) => createMutation.mutate(payload)}
          onEdit={(payload) => editMutation.mutate(payload)}
          onChangeSlug={(payload) => slugMutation.mutate(payload)}
          onClose={() => setModalState(null)}
        />
      )}

      {notebookEditOpen && (
        <NotebookFormModal
          mode="edit"
          title={notebookTitleDraft}
          description={notebookDescDraft}
          slug={notebook.slug}
          visibility={notebook.visibility}
          submitted={notebookEditSubmitted}
          pending={updateNotebookMutation.isPending}
          error={updateNotebookMutation.error}
          onTitleChange={(event) => setNotebookTitleDraft(event.target.value)}
          onDescriptionChange={setNotebookDescDraft}
          onSlugChange={() => undefined}
          onVisibilityChange={() => undefined}
          onSubmit={handleNotebookEditSubmit}
          onClose={() => setNotebookEditOpen(false)}
        />
      )}

      {notebookPanelMode && (
        <NotebookPanel
          key={`${notebook.id}-${notebookPanelMode}`}
          notebook={notebook}
          mode={notebookPanelMode}
          onClose={() => setNotebookPanelMode(null)}
          onChanged={invalidateNotebook}
          onRenamed={(nextSlug) => {
            const nextBase = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(nextSlug)}`;
            const target = pageSlug ? `${nextBase}/${encodeURIComponent(pageSlug)}` : nextBase;
            void navigate(target, { replace: true });
          }}
        />
      )}

      {confirmTrashNotebook && (
        <Modal
          title={t('notebooks.trash')}
          subtitle={notebook.title}
          onClose={() => setConfirmTrashNotebook(false)}
        >
          <div className="flex flex-col gap-4">
            <p className="text-sm text-ink">{t('notebooks.confirmTrash')}</p>
            <div className="flex justify-end gap-2">
              <button
                className="btn btn--text"
                type="button"
                disabled={trashNotebookMutation.isPending}
                onClick={() => setConfirmTrashNotebook(false)}
              >
                {t('notebooks.cancel')}
              </button>
              <button
                className="btn btn--filled"
                type="button"
                disabled={trashNotebookMutation.isPending}
                onClick={() => trashNotebookMutation.mutate()}
              >
                {t('notebooks.confirm')}
              </button>
            </div>
          </div>
        </Modal>
      )}

      {trashConfirmNode && (
        <Modal
          title={t('pages.trash')}
          subtitle={trashConfirmNode.title}
          onClose={() => setTrashConfirmNode(null)}
        >
          <div className="flex flex-col gap-4">
            <p className="text-sm text-ink">{t('pages.confirmTrash')}</p>
            <div className="flex justify-end gap-2">
              <button
                className="btn btn--text"
                type="button"
                disabled={trashMutation.isPending}
                onClick={() => setTrashConfirmNode(null)}
              >
                {t('notebooks.cancel')}
              </button>
              <button
                className="btn btn--filled"
                type="button"
                disabled={trashMutation.isPending}
                onClick={() => trashMutation.mutate(trashConfirmNode.id)}
              >
                {t('notebooks.confirm')}
              </button>
            </div>
          </div>
        </Modal>
      )}

      {trashOpen && (
        <PageTrashModal
          notebookId={notebook.id}
          notebookTitle={notebook.title}
          onClose={() => setTrashOpen(false)}
          onChanged={invalidatePages}
        />
      )}
    </div>
  );
}
