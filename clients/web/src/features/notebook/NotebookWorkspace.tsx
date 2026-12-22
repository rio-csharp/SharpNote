import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
  lazy,
  Suspense,
  useCallback,
  useEffect,
  useMemo,
  useRef,
  useState,
  type MouseEvent as ReactMouseEvent,
} from 'react';
import { Link, useLocation, useNavigate, useParams } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { HttpError } from '@core/http/http-error';
import { useTranslator } from '@core/i18n/translator';
import {
  accessCodeStorage,
  captureAccessCodeFromLocation,
  clearPendingAccessCode,
  extractHashAccessCode,
  normalizeAccessCode,
  peekPendingAccessCode,
  stripAccessCodeFromHash,
} from '@core/notebooks/access-code-storage';
import { notebookApi, type NotebookRead } from '@core/notebooks/notebook-api';
import { NotebookFormModal } from '@core/notebooks/NotebookFormModal';
import { NotebookPanel, type PanelMode } from '@core/notebooks/NotebookPanel';
import { pageApi, type PageTreeNode } from '@core/pages/page-api';
import { SearchModal } from '@core/search/SearchModal';
import type { SearchNoteHit } from '@core/search/search-api';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { HeaderControls } from '@core/ui/HeaderControls';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { AccessCodeGate } from './AccessCodeGate';
import type { OutlineItem } from './editor/block-adapter';
import type { EditorHeaderState } from './editor/EditorHeaderActions';
import type { PageEditorHandle } from './editor/PageEditor';
import { PageMoveDialog } from './PageMoveDialog';
import { PageSlugDialog } from './PageSlugDialog';
import { PageTrashModal } from './PageTrashModal';
import {
  collectParentIds,
  countDescendants,
  filterPageTree,
  findNodeById,
} from './page-tree-utils';
import { PanelResizer } from './PanelResizer';
import { RightPanel } from './RightPanel';
import { usePageMutations } from './use-page-mutations';
import { usePageNavigation } from './use-page-navigation';
import { WorkspaceHeader } from './WorkspaceHeader';
import { WorkspaceSidebar } from './WorkspaceSidebar';

const LazyPageEditor = lazy(() =>
  import('./editor/PageEditor').then((module) => ({ default: module.PageEditor })),
);

const WIDTH_STORAGE_KEY = 'sharpnote.pageWidth';
const SIDEBAR_WIDTH_STORAGE_KEY = 'sharpnote.sidebarWidth';
const RIGHT_PANEL_WIDTH_STORAGE_KEY = 'sharpnote.rightPanelWidth';
const DEFAULT_SIDEBAR_WIDTH = 256;
const DEFAULT_RIGHT_PANEL_WIDTH = 288;
const MIN_SIDEBAR_WIDTH = 200;
const MAX_SIDEBAR_WIDTH = 480;
const MIN_RIGHT_PANEL_WIDTH = 240;
const MAX_RIGHT_PANEL_WIDTH = 560;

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

function readStoredWidth(key: string, fallback: number, min: number, max: number): number {
  try {
    const raw = localStorage.getItem(key);
    if (!raw) return fallback;
    const value = Number(raw);
    if (!Number.isFinite(value)) return fallback;
    return Math.min(max, Math.max(min, Math.round(value)));
  } catch {
    return fallback;
  }
}

function rememberWidth(key: string, value: number): void {
  try {
    localStorage.setItem(key, String(value));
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
  const location = useLocation();
  const queryClient = useQueryClient();
  const { user, isAuthenticated } = useAuth();

  const [initialStoredCode] = useState<string | null>(() =>
    accessCodeStorage.get(userName, notebookSlug),
  );
  const [hasInitialCandidate] = useState<boolean>(
    () =>
      peekPendingAccessCode(userName, notebookSlug) !== null ||
      extractHashAccessCode(location.hash).code !== null,
  );
  const [accessCode, setAccessCode] = useState<string | null>(initialStoredCode);
  const [codeEpoch, setCodeEpoch] = useState(0);
  const pendingCandidateRef = useRef<string | null>(null);
  const accessCodeRef = useRef<string | null>(initialStoredCode);
  const processedHashRef = useRef<string | null>(null);

  const [confirmPublishNotebook, setConfirmPublishNotebook] = useState(false);
  const [expandedIds, setExpandedIds] = useState<Set<string>>(() => new Set());
  const [autoExpandedForPageId, setAutoExpandedForPageId] = useState<string | null>(null);
  const [leftOpen, setLeftOpen] = useState(true);
  const [mobileSidebarOpen, setMobileSidebarOpen] = useState(false);
  const [rightOpen, setRightOpen] = useState(true);
  const [mobileRightOpen, setMobileRightOpen] = useState(false);
  const [fullWidth, setFullWidth] = useState(readStoredFullWidth);
  const [sidebarWidth, setSidebarWidth] = useState(() =>
    readStoredWidth(
      SIDEBAR_WIDTH_STORAGE_KEY,
      DEFAULT_SIDEBAR_WIDTH,
      MIN_SIDEBAR_WIDTH,
      MAX_SIDEBAR_WIDTH,
    ),
  );
  const [rightPanelWidth, setRightPanelWidth] = useState(() =>
    readStoredWidth(
      RIGHT_PANEL_WIDTH_STORAGE_KEY,
      DEFAULT_RIGHT_PANEL_WIDTH,
      MIN_RIGHT_PANEL_WIDTH,
      MAX_RIGHT_PANEL_WIDTH,
    ),
  );
  const [pageRefreshing, setPageRefreshing] = useState(false);
  const [search, setSearch] = useState('');

  const [notebookMenuOpen, setNotebookMenuOpen] = useState(false);
  const [notebookPanelMode, setNotebookPanelMode] = useState<PanelMode | null>(null);
  const [notebookEditOpen, setNotebookEditOpen] = useState(false);
  const [confirmTrashNotebook, setConfirmTrashNotebook] = useState(false);

  const [inlineCreateParentId, setInlineCreateParentId] = useState<string | null | undefined>(
    undefined,
  );
  const [inlineRenameId, setInlineRenameId] = useState<string | null>(null);
  const [slugDialogNode, setSlugDialogNode] = useState<PageTreeNode | null>(null);
  const [moveDialogPageId, setMoveDialogPageId] = useState<string | null>(null);
  const [trashOpen, setTrashOpen] = useState(false);
  const [trashConfirmState, setTrashConfirmState] = useState<{
    id: string;
    title: string;
    descendantCount: number;
  } | null>(null);
  const [actionError, setActionError] = useState<unknown>(null);

  const [outlineState, setOutlineState] = useState<{
    pageId: string | null;
    items: OutlineItem[];
  }>({ pageId: null, items: [] });
  const [editorHeaderState, setEditorHeaderState] = useState<EditorHeaderState | null>(null);
  const [editorDirty, setEditorDirty] = useState(false);
  const [pendingNavHref, setPendingNavHref] = useState<string | null>(null);
  const [pendingNavState, setPendingNavState] = useState<{ revealBlockId?: string | null } | null>(
    null,
  );
  const [searchModalOpen, setSearchModalOpen] = useState(false);
  const editorRef = useRef<PageEditorHandle | null>(null);
  const locationRevealBlockId =
    (location.state as { revealBlockId?: string | null } | null)?.revealBlockId ?? null;

  const userId = user?.id ?? null;
  const baseUrl = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}`;

  const notebookQueryKey = [
    'notebook-by-url',
    userId,
    isAuthenticated,
    userName,
    notebookSlug,
    codeEpoch,
  ] as const;

  const notebookQuery = useQuery({
    queryKey: notebookQueryKey,
    queryFn: async ({ signal }) => {
      const hashCandidate = extractHashAccessCode(location.hash).code;
      if (hashCandidate !== null) {
        processedHashRef.current = location.hash;
      }
      const rawCandidate =
        pendingCandidateRef.current ??
        peekPendingAccessCode(userName, notebookSlug) ??
        hashCandidate;
      const candidate = rawCandidate ? normalizeAccessCode(rawCandidate) : null;
      const codeToTry = candidate ?? accessCodeRef.current;

      try {
        const result = await notebookApi.getByUrl(userName, notebookSlug, codeToTry, signal);
        if (candidate) {
          pendingCandidateRef.current = null;
          clearPendingAccessCode(userName, notebookSlug);
          if (result.accessKind === 'access-code') {
            accessCodeStorage.set(userName, notebookSlug, candidate);
            accessCodeRef.current = candidate;
            setAccessCode(candidate);
          }
        } else if (codeToTry && result.accessKind !== 'access-code') {
          accessCodeStorage.clear(userName, notebookSlug);
          accessCodeRef.current = null;
          setAccessCode(null);
        }
        return result;
      } catch (error) {
        if (signal.aborted || (error instanceof DOMException && error.name === 'AbortError')) {
          throw error;
        }
        const isExplicitRejection = error instanceof HttpError && error.status === 404;
        if (candidate && isExplicitRejection) {
          pendingCandidateRef.current = null;
          clearPendingAccessCode(userName, notebookSlug);
        }
        if (isExplicitRejection && !candidate && accessCodeRef.current) {
          accessCodeStorage.clear(userName, notebookSlug);
          accessCodeRef.current = null;
          setAccessCode(null);
        }
        throw error;
      }
    },
    retry: false,
    staleTime: (query) => (hasInitialCandidate && !query.state.data ? 0 : 5_000),
  });

  useEffect(() => {
    const { code } = extractHashAccessCode(location.hash);
    if (code === null) {
      captureAccessCodeFromLocation();
      return;
    }

    const normalized = normalizeAccessCode(code);
    captureAccessCodeFromLocation();
    const shouldRefetch = processedHashRef.current !== location.hash;
    processedHashRef.current = location.hash;
    const cleaned = stripAccessCodeFromHash(location.hash);
    const preservedState: unknown = location.state;
    void navigate(`${location.pathname}${location.search}${cleaned}`, {
      replace: true,
      state: preservedState,
    });

    if (normalized && shouldRefetch) {
      pendingCandidateRef.current = normalized;
      void queryClient.refetchQueries({
        queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug],
      });
    }
  }, [
    location.hash,
    location.pathname,
    location.search,
    location.state,
    navigate,
    queryClient,
    userId,
    isAuthenticated,
    userName,
    notebookSlug,
  ]);

  const notebook = notebookQuery.data ?? null;
  const notebookId = notebook?.id ?? null;
  const isOwner = notebook?.accessKind === 'owner';
  const canWrite = isOwner;
  const canManage = isOwner;

  const treeQueryKey = useMemo(
    () => ['pages', notebookId, 'tree', userId, codeEpoch] as const,
    [notebookId, userId, codeEpoch],
  );

  const treeQuery = useQuery({
    queryKey: treeQueryKey,
    queryFn: async ({ signal }) => {
      try {
        return await pageApi.tree(notebookId!, accessCodeRef.current, signal);
      } catch (error) {
        if (
          error instanceof HttpError &&
          error.status === 404 &&
          notebook?.accessKind === 'access-code' &&
          accessCodeRef.current
        ) {
          accessCodeStorage.clear(userName, notebookSlug);
          accessCodeRef.current = null;
          setAccessCode(null);
          if (notebookId) {
            queryClient.removeQueries({ queryKey: ['pages', notebookId] });
          }
          void queryClient.invalidateQueries({
            queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug],
          });
        }
        throw error;
      }
    },
    enabled: notebookId !== null,
  });

  const tree = useMemo(() => treeQuery.data ?? [], [treeQuery.data]);
  const isSearching = search.trim().length > 0;
  const visibleTree = useMemo(() => filterPageTree(tree, search), [tree, search]);

  const {
    activeTreeNode,
    pageId,
    prevPage: resolvedPrevPage,
    nextPage: resolvedNextPage,
    breadcrumbs: resolvedBreadcrumbs,
    setRenamingPage,
  } = usePageNavigation({
    tree,
    treeSuccess: treeQuery.isSuccess,
    treeFetching: treeQuery.isFetching,
    pageSlug,
    baseUrl,
  });

  const pageQuery = useQuery({
    queryKey: ['pages', notebookId, 'by-id', pageId, userId, codeEpoch],
    queryFn: async ({ signal }) => {
      try {
        return await pageApi.get(pageId!, accessCodeRef.current, signal);
      } catch (error) {
        if (
          error instanceof HttpError &&
          error.status === 404 &&
          notebook?.accessKind === 'access-code' &&
          accessCodeRef.current
        ) {
          void queryClient.invalidateQueries({
            queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug],
          });
        }
        throw error;
      }
    },
    enabled: notebookId !== null && pageId !== null,
    retry: false,
  });

  const activePage = pageQuery.data ?? null;

  const handleOutlineChange = useCallback(
    (items: OutlineItem[]) => {
      setOutlineState({ pageId: activePage?.id ?? null, items });
    },
    [activePage?.id],
  );

  const handleRevealHandled = useCallback(() => {
    if (locationRevealBlockId) {
      void navigate(location.pathname + location.search, { replace: true, state: null });
    }
  }, [locationRevealBlockId, location.pathname, location.search, navigate]);

  useEffect(() => {
    if (!notebook) {
      return;
    }
    document.title = activePage
      ? `${activePage.title} · ${notebook.title} · SharpNote`
      : `${notebook.title} · SharpNote`;
  }, [notebook, activePage]);

  useDismissibleMenu(notebookMenuOpen, () => setNotebookMenuOpen(false), '[data-notebook-menu]');

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if ((event.metaKey || event.ctrlKey) && !event.altKey && event.key.toLowerCase() === 'k') {
        event.preventDefault();
        setSearchModalOpen(true);
      }
    };

    document.addEventListener('keydown', onKeyDown);
    return () => document.removeEventListener('keydown', onKeyDown);
  }, []);

  if (activePage && resolvedBreadcrumbs.length > 1 && autoExpandedForPageId !== activePage.id) {
    setAutoExpandedForPageId(activePage.id);
    setExpandedIds((current) => {
      const next = new Set(current);
      for (const crumb of resolvedBreadcrumbs.slice(0, -1)) {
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
      void queryClient.invalidateQueries({ queryKey: ['notes-search', notebookId] });
    }
  }

  function invalidateNotebooks(): void {
    void queryClient.invalidateQueries({ queryKey: ['notebooks'] });
    void queryClient.invalidateQueries({ queryKey: ['notes-search', null] });
  }

  function invalidateNotebook(): void {
    void queryClient.invalidateQueries({ queryKey: notebookQueryKey });
    invalidateNotebooks();
  }

  const expandParent = useCallback((parentId: string) => {
    setExpandedIds((current) => new Set(current).add(parentId));
  }, []);

  const pageMutations = usePageMutations({
    notebookId,
    treeQueryKey,
    baseUrl,
    pageSlug,
    activePage,
    tree,
    editorDirty,
    onPendingNavHref: setPendingNavHref,
    onExpandParent: expandParent,
    onCloseSlugDialog: () => setSlugDialogNode(null),
    onCloseMoveDialog: () => setMoveDialogPageId(null),
    onCloseTrashConfirm: () => setTrashConfirmState(null),
    onRenamingPage: setRenamingPage,
    onActionError: setActionError,
  });

  async function handleRefreshPage(): Promise<void> {
    if (!activePage || !notebookId) return;
    setPageRefreshing(true);
    try {
      await Promise.all([
        pageQuery.refetch(),
        queryClient.refetchQueries({ queryKey: ['pages', notebookId, 'blocks', activePage.id] }),
      ]);
    } finally {
      setPageRefreshing(false);
    }
  }

  function handleAiWorkspaceMutated(): void {
    invalidatePages();
    invalidateNotebook();
    if (activePage && notebookId) {
      void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'blocks', activePage.id] });
    }
  }

  const updateNotebookMutation = useMutation({
    mutationFn: (payload: { title: string; description: string | null; icon: string | null }) =>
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
      if (notebookId) {
        queryClient.removeQueries({ queryKey: ['pages', notebookId] });
        queryClient.removeQueries({ queryKey: ['notes-search', notebookId] });
      }
      queryClient.removeQueries({ queryKey: notebookQueryKey });
      invalidateNotebooks();
      void navigate('/', { replace: true });
    },
    onError: (error) => {
      setConfirmTrashNotebook(false);
      setActionError(error);
    },
  });

  const inlinePending = pageMutations.createMutation.isPending || pageMutations.renameMutation.isPending;
  const mutationPending = visibilityMutation.isPending || trashNotebookMutation.isPending;

  function openNotebookEdit(): void {
    if (!notebook) {
      return;
    }
    setNotebookMenuOpen(false);
    updateNotebookMutation.reset();
    setNotebookEditOpen(true);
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

  function handleUnlocked(code: string | null, unlockedNotebook: NotebookRead): void {
    if (code) {
      accessCodeStorage.set(userName, notebookSlug, code);
      accessCodeRef.current = code;
      setAccessCode(code);
    }
    const nextEpoch = codeEpoch + 1;
    setCodeEpoch(nextEpoch);
    queryClient.setQueryData(
      ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug, nextEpoch],
      unlockedNotebook,
    );
  }

  function handleForgetCode(): void {
    accessCodeStorage.clear(userName, notebookSlug);
    accessCodeRef.current = null;
    setAccessCode(null);
    queryClient.removeQueries({ queryKey: notebookQueryKey });
    if (notebookId) {
      queryClient.removeQueries({ queryKey: ['pages', notebookId] });
      queryClient.removeQueries({ queryKey: ['notes-search', notebookId] });
    }
    setCodeEpoch((n) => n + 1);
  }

  function handleCopyCanonicalLink(node: PageTreeNode): void {
    const url = `${window.location.origin}${baseUrl}/${encodeURIComponent(node.slug)}`;
    void navigator.clipboard?.writeText(url).catch(() => {
      // Ignore clipboard failures in restricted environments.
    });
  }

  function handleTrashRequest(node: PageTreeNode): void {
    // Always resolve in the complete active tree, never the filtered view.
    const fullNode = findNodeById(tree, node.id) ?? node;
    const descendantCount = countDescendants(fullNode);
    if (descendantCount === 0) {
      pageMutations.trashMutation.mutate(fullNode.id);
      return;
    }
    setTrashConfirmState({
      id: fullNode.id,
      title: fullNode.title,
      descendantCount,
    });
  }

  const moveDialogNode = moveDialogPageId ? findNodeById(tree, moveDialogPageId) : null;

  const notebookNotFound =
    notebookQuery.isError &&
    notebookQuery.error instanceof HttpError &&
    notebookQuery.error.status === 404;

  const fallbackHeader = (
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
  );

  if (notebookQuery.isPending) {
    return (
      <div className="flex h-dvh w-full flex-col">
        {fallbackHeader}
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
        {fallbackHeader}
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
        {fallbackHeader}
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
    (pageId === null && treeQuery.isSuccess && !treeQuery.isFetching) ||
    (pageQuery.error instanceof HttpError && pageQuery.error.status === 404);

  const sidebarContent = (
    <WorkspaceSidebar
      notebook={notebook}
      userName={userName}
      notebookSlug={notebookSlug}
      baseUrl={baseUrl}
      canWrite={canWrite}
      canManage={canManage}
      isOwner={isOwner}
      search={search}
      isSearching={isSearching}
      notebookMenuOpen={notebookMenuOpen}
      mutationPending={mutationPending || inlinePending}
      movePending={pageMutations.movePending}
      treePending={treeQuery.isPending}
      treeError={treeQuery.isError ? treeQuery.error : null}
      tree={tree}
      visibleTree={visibleTree}
      activePageId={activePage?.id ?? activeTreeNode?.id ?? null}
      expandedIds={effectiveExpandedIds}
      inlineCreateParentId={inlineCreateParentId}
      inlineRenameId={inlineRenameId}
      onCloseMobileSidebar={() => setMobileSidebarOpen(false)}
      onToggleNotebookMenu={() => setNotebookMenuOpen((open) => !open)}
      onCloseNotebookMenu={() => setNotebookMenuOpen(false)}
      onStartCreateRoot={() => {
        if (inlinePending) return;
        setInlineRenameId(null);
        setInlineCreateParentId(null);
      }}
      onStartCreateChild={(node) => {
        if (inlinePending) return;
        setInlineRenameId(null);
        setExpandedIds((current) => new Set(current).add(node.id));
        setInlineCreateParentId(node.id);
      }}
      onCommitInlineCreate={(parentId, title, onError) => {
        pageMutations.createMutation.mutate(
          { title, parentId },
          { onSuccess: () => setInlineCreateParentId(undefined), onError },
        );
      }}
      onCancelInlineCreate={() => setInlineCreateParentId(undefined)}
      onStartRename={(id) => {
        if (inlinePending) return;
        setInlineCreateParentId(undefined);
        setInlineRenameId(id);
      }}
      onCommitRename={(id, title, onError) => {
        pageMutations.renameMutation.mutate(
          { pageId: id, value: title },
          { onSuccess: () => setInlineRenameId(null), onError },
        );
      }}
      onCancelRename={() => setInlineRenameId(null)}
      onCommitIcon={(id, icon) => pageMutations.iconMutation.mutate({ pageId: id, value: icon })}
      onOpenMove={(node) => setMoveDialogPageId(node.id)}
      onOpenTrash={() => setTrashOpen(true)}
      onOpenNotebookEdit={openNotebookEdit}
      onOpenNotebookPanel={(mode) => setNotebookPanelMode(mode)}
      onToggleVisibility={() => {
        if (notebook.visibility === 'public') {
          visibilityMutation.mutate('private');
        } else {
          setConfirmPublishNotebook(true);
        }
      }}
      onConfirmTrashNotebook={() => setConfirmTrashNotebook(true)}
      onSearchChange={setSearch}
      onForgetCode={handleForgetCode}
      onRefreshTree={() => void treeQuery.refetch()}
      treeRefreshing={treeQuery.isFetching}
      onToggleExpand={toggleExpand}
      onChangeSlug={(node) => {
        pageMutations.slugMutation.reset();
        setSlugDialogNode(node);
      }}
      onCopyLink={handleCopyCanonicalLink}
      onTrashPage={handleTrashRequest}
      onMovePage={(id, move) => pageMutations.movePage(id, move)}
    />
  );

  const visibleOutline = outlineState.pageId === activePage?.id ? outlineState.items : [];

  function handleSelectOutline(item: OutlineItem): void {
    editorRef.current?.revealBlock(item.id);
  }

  function handleSelectSearchHit(hit: SearchNoteHit): void {
    setSearchModalOpen(false);
    const targetUrl = `/n/${encodeURIComponent(hit.ownerUserName)}/${encodeURIComponent(hit.notebookSlug)}/${encodeURIComponent(hit.pageSlug)}`;
    if (activePage?.id === hit.pageId && notebook?.id === hit.notebookId) {
      if (hit.blockId) {
        editorRef.current?.revealBlock(hit.blockId);
      }
      return;
    }
    const nextState = hit.blockId ? { revealBlockId: hit.blockId } : null;
    if (editorDirty) {
      setPendingNavHref(targetUrl);
      setPendingNavState(nextState);
      return;
    }
    void navigate(targetUrl, nextState ? { state: nextState } : undefined);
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

  const activeChildren = activeTreeNode?.children ?? [];
  const childDirectory =
    activeChildren.length > 0 ? (
      <div className="flex flex-col gap-3 rounded-2xl border border-line-strong/30 bg-card/45 p-5">
        <p className="text-xs font-medium tracking-wide text-muted uppercase">
          {t('pages.childrenDirectoryTitle')}
        </p>
        <ul className="flex flex-col gap-1">
          {activeChildren.map((child) => (
            <li key={child.id}>
              <Link
                to={`${baseUrl}/${encodeURIComponent(child.slug)}`}
                className="flex items-center gap-2 rounded-xl px-3 py-2 text-sm text-ink transition-colors hover:bg-ink/6 hover:text-primary"
              >
                {child.icon ? (
                  <span className="shrink-0 text-base leading-none" aria-hidden="true">
                    {child.icon}
                  </span>
                ) : (
                  <svg
                    className="h-4 w-4 shrink-0 text-muted"
                    viewBox="0 0 24 24"
                    fill="none"
                    stroke="currentColor"
                    strokeWidth={1.8}
                    strokeLinecap="round"
                    strokeLinejoin="round"
                    aria-hidden="true"
                  >
                    <path d="M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8l-5-5Z" />
                    <path d="M14 3v5h5" />
                  </svg>
                )}
                <span className="min-w-0 flex-1 truncate">{child.title}</span>
              </Link>
            </li>
          ))}
        </ul>
      </div>
    ) : null;

  return (
    <div
      className="flex h-dvh w-full overflow-hidden"
      onClickCapture={handleWorkspaceClickCapture}
    >
      {leftOpen && (
        <>
          <aside
            aria-label={t('pages.sidebar')}
            style={{ width: sidebarWidth, maxWidth: '40vw' }}
            className="hidden shrink-0 flex-col border-r border-line-strong/30 bg-card/65 backdrop-blur-md lg:flex"
          >
            {sidebarContent}
          </aside>
          <PanelResizer
            label={t('pages.resizeSidebar')}
            value={sidebarWidth}
            min={MIN_SIDEBAR_WIDTH}
            max={MAX_SIDEBAR_WIDTH}
            defaultValue={DEFAULT_SIDEBAR_WIDTH}
            onChange={setSidebarWidth}
            onCommit={(next) => rememberWidth(SIDEBAR_WIDTH_STORAGE_KEY, next)}
            className="hidden lg:flex"
          />
        </>
      )}

      {mobileSidebarOpen && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label={t('pages.sidebar')}
          className="fixed inset-0 z-40 flex lg:hidden"
          onKeyDown={(event) => {
            if (event.key === 'Escape') {
              event.preventDefault();
              setMobileSidebarOpen(false);
            }
          }}
        >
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
        <a
          href="#workspace-main"
          className="sr-only focus:not-sr-only focus:absolute focus:top-2 focus:left-2 focus:z-50 focus:rounded-lg focus:bg-elevated focus:px-3 focus:py-1.5 focus:text-xs focus:font-medium focus:text-ink focus:shadow-md"
        >
          {t('pages.skipToContent')}
        </a>
        <WorkspaceHeader
          notebook={notebook}
          baseUrl={baseUrl}
          activePage={activePage}
          breadcrumbs={resolvedBreadcrumbs}
          leftOpen={leftOpen}
          rightOpen={rightOpen}
          mobileRightOpen={mobileRightOpen}
          fullWidth={fullWidth}
          pageRefreshing={pageRefreshing}
          editorHeaderState={editorHeaderState}
          onRefreshPage={() => void handleRefreshPage()}
          onOpenSearch={() => setSearchModalOpen(true)}
          onOpenMobileSidebar={() => setMobileSidebarOpen(true)}
          onToggleLeftSidebar={() => setLeftOpen((open) => !open)}
          onToggleFullWidth={toggleFullWidth}
          onOpenMobileRightPanel={() => setMobileRightOpen(true)}
          onToggleRightPanel={() => setRightOpen((open) => !open)}
        />

        <div className="relative flex min-h-0 flex-1 flex-col">
          {!fullWidth && activePage && !editorHeaderState?.isEditing && resolvedPrevPage && (
            <Link
              to={`${baseUrl}/${encodeURIComponent(resolvedPrevPage.slug)}`}
              aria-label={`${t('pages.prevPage')}: ${resolvedPrevPage.title}`}
              title={`${t('pages.prevPage')}: ${resolvedPrevPage.title}`}
              className="absolute top-1/2 left-3 z-10 hidden h-10 w-10 -translate-y-1/2 items-center justify-center rounded-full border border-line-strong/35 bg-elevated/85 text-muted shadow-sm backdrop-blur-sm transition-colors hover:bg-elevated hover:text-ink md:inline-flex"
            >
              <svg
                className="h-5 w-5"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.8}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <path d="m15 18-6-6 6-6" />
              </svg>
            </Link>
          )}

          {!fullWidth && activePage && !editorHeaderState?.isEditing && resolvedNextPage && (
            <Link
              to={`${baseUrl}/${encodeURIComponent(resolvedNextPage.slug)}`}
              aria-label={`${t('pages.nextPage')}: ${resolvedNextPage.title}`}
              title={`${t('pages.nextPage')}: ${resolvedNextPage.title}`}
              className="absolute top-1/2 right-3 z-10 hidden h-10 w-10 -translate-y-1/2 items-center justify-center rounded-full border border-line-strong/35 bg-elevated/85 text-muted shadow-sm backdrop-blur-sm transition-colors hover:bg-elevated hover:text-ink md:inline-flex"
            >
              <svg
                className="h-5 w-5"
                viewBox="0 0 24 24"
                fill="none"
                stroke="currentColor"
                strokeWidth={1.8}
                strokeLinecap="round"
                strokeLinejoin="round"
                aria-hidden="true"
              >
                <path d="m9 18 6-6-6-6" />
              </svg>
            </Link>
          )}

          <section
            id="workspace-main"
            className="flex min-h-0 flex-1 flex-col gap-4 overflow-y-auto px-5 py-6 sm:px-10 sm:py-8"
          >
            {actionFailure && (
              <p
                className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
                role="alert"
              >
                {actionFailure.message}
              </p>
            )}

            {pageSlug === null ? (
              <div className={`mx-auto w-full flex-1 ${fullWidth ? '' : 'md:max-w-3xl'}`} />
            ) : pageQuery.isPending && !pageNotFound && (pageId !== null || !treeQuery.isError) ? (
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
                  {describeProblem(pageId ? pageQuery.error : treeQuery.error, t).message}
                </p>
                <button
                  className="btn btn--tonal"
                  type="button"
                  onClick={() => void (pageId ? pageQuery : treeQuery).refetch()}
                >
                  {t('notebooks.retry')}
                </button>
              </div>
            ) : (
              <div
                className={`mx-auto flex w-full flex-1 flex-col ${fullWidth ? '' : 'md:max-w-3xl'}`}
              >
                <Suspense
                  fallback={
                    <div className="flex flex-1 items-center justify-center py-12">
                      <p className="text-sm text-muted" role="status">
                        {t('notebooks.loading')}
                      </p>
                    </div>
                  }
                >
                  <LazyPageEditor
                    key={activePage.id}
                    ref={editorRef}
                    page={activePage}
                    accessCode={accessCode}
                    codeEpoch={codeEpoch}
                    canWrite={canWrite}
                    emptyContentFallback={childDirectory}
                    onHeaderStateChange={setEditorHeaderState}
                    initialRevealBlockId={locationRevealBlockId}
                    onRevealHandled={handleRevealHandled}
                    onPageUpdated={invalidatePages}
                    onOutlineChange={handleOutlineChange}
                    onDirtyChange={setEditorDirty}
                  />
                </Suspense>

                {!editorHeaderState?.isEditing && Boolean(resolvedPrevPage ?? resolvedNextPage) && (
                  <nav
                    aria-label={`${t('pages.prevPage')} / ${t('pages.nextPage')}`}
                    className={`mt-auto grid grid-cols-2 gap-3 border-t border-ink/8 pt-5 pb-8 ${fullWidth ? '' : 'md:hidden'}`}
                  >
                    {resolvedPrevPage ? (
                      <Link
                        to={`${baseUrl}/${encodeURIComponent(resolvedPrevPage.slug)}`}
                        className="group flex min-w-0 items-center gap-2.5 rounded-xl border border-line-strong/30 bg-card/60 px-3.5 py-2.5 text-left transition-colors hover:bg-card"
                      >
                        <svg
                          className="h-4 w-4 shrink-0 text-muted transition-transform group-hover:-translate-x-0.5 group-hover:text-ink"
                          viewBox="0 0 24 24"
                          fill="none"
                          stroke="currentColor"
                          strokeWidth={1.8}
                          strokeLinecap="round"
                          strokeLinejoin="round"
                          aria-hidden="true"
                        >
                          <path d="m15 18-6-6 6-6" />
                        </svg>
                        <span className="flex min-w-0 flex-col">
                          <span className="text-[0.6875rem] text-muted">{t('pages.prevPage')}</span>
                          <span className="truncate text-sm font-medium text-ink">
                            {resolvedPrevPage.title}
                          </span>
                        </span>
                      </Link>
                    ) : (
                      <div />
                    )}

                    {resolvedNextPage ? (
                      <Link
                        to={`${baseUrl}/${encodeURIComponent(resolvedNextPage.slug)}`}
                        className="group flex min-w-0 items-center justify-end gap-2.5 rounded-xl border border-line-strong/30 bg-card/60 px-3.5 py-2.5 text-right transition-colors hover:bg-card"
                      >
                        <span className="flex min-w-0 flex-col">
                          <span className="text-[0.6875rem] text-muted">{t('pages.nextPage')}</span>
                          <span className="truncate text-sm font-medium text-ink">
                            {resolvedNextPage.title}
                          </span>
                        </span>
                        <svg
                          className="h-4 w-4 shrink-0 text-muted transition-transform group-hover:translate-x-0.5 group-hover:text-ink"
                          viewBox="0 0 24 24"
                          fill="none"
                          stroke="currentColor"
                          strokeWidth={1.8}
                          strokeLinecap="round"
                          strokeLinejoin="round"
                          aria-hidden="true"
                        >
                          <path d="m9 18 6-6-6-6" />
                        </svg>
                      </Link>
                    ) : (
                      <div />
                    )}
                  </nav>
                )}
              </div>
            )}
          </section>
        </div>
      </div>

      {rightOpen && (
        <>
          <PanelResizer
            label={t('pages.resizeRightPanel')}
            value={rightPanelWidth}
            min={MIN_RIGHT_PANEL_WIDTH}
            max={MAX_RIGHT_PANEL_WIDTH}
            defaultValue={DEFAULT_RIGHT_PANEL_WIDTH}
            direction={-1}
            onChange={setRightPanelWidth}
            onCommit={(next) => rememberWidth(RIGHT_PANEL_WIDTH_STORAGE_KEY, next)}
            className="hidden md:flex"
          />
          <aside
            aria-label={t('pages.toggleRightPanel')}
            style={{ width: rightPanelWidth, maxWidth: '40vw' }}
            className="hidden shrink-0 flex-col border-l border-line-strong/30 bg-card/65 backdrop-blur-md md:flex"
          >
            <RightPanel
              notebookId={notebook.id}
              userName={userName}
              notebookSlug={notebookSlug}
              activePage={activePage}
              activeTreeNode={activeTreeNode}
              outline={visibleOutline}
              onSelectOutline={handleSelectOutline}
              onWorkspaceMutated={handleAiWorkspaceMutated}
            />
          </aside>
        </>
      )}

      {mobileRightOpen && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label={t('pages.toggleRightPanel')}
          className="fixed inset-0 z-40 flex justify-end md:hidden"
          onKeyDown={(event) => {
            if (event.key === 'Escape') {
              event.preventDefault();
              setMobileRightOpen(false);
            }
          }}
        >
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
              notebookId={notebook.id}
              userName={userName}
              notebookSlug={notebookSlug}
              activePage={activePage}
              activeTreeNode={activeTreeNode}
              outline={visibleOutline}
              onSelectOutline={handleSelectOutline}
              onWorkspaceMutated={handleAiWorkspaceMutated}
              onClose={() => setMobileRightOpen(false)}
            />
          </aside>
        </div>
      )}

      {pendingNavHref && (
        <ConfirmModal
          title={t('editor.unsavedTitle')}
          body={t('editor.unsavedBody')}
          cancelLabel={t('editor.keepEditing')}
          confirmLabel={t('editor.discard')}
          confirmTone="danger"
          onCancel={() => {
            setPendingNavHref(null);
            setPendingNavState(null);
          }}
          onConfirm={() => {
            editorRef.current?.discardDraft();
            const target = pendingNavHref;
            const nextState = pendingNavState;
            setPendingNavHref(null);
            setPendingNavState(null);
            setEditorDirty(false);
            void navigate(target, nextState ? { state: nextState } : undefined);
          }}
        />
      )}

      {searchModalOpen && (
        <SearchModal
          currentNotebook={{ id: notebook.id, title: notebook.title }}
          accessCode={accessCode}
          codeEpoch={codeEpoch}
          canSearchAll={isAuthenticated}
          onSelectHit={handleSelectSearchHit}
          onClose={() => setSearchModalOpen(false)}
        />
      )}

      {slugDialogNode && (
        <PageSlugDialog
          key={slugDialogNode.id}
          pageId={slugDialogNode.id}
          title={slugDialogNode.title}
          initialSlug={slugDialogNode.slug}
          pending={pageMutations.slugMutation.isPending}
          error={pageMutations.slugMutation.error}
          onSubmit={(payload) => pageMutations.slugMutation.mutate(payload)}
          onClose={() => setSlugDialogNode(null)}
        />
      )}

      {moveDialogNode && (
        <PageMoveDialog
          key={moveDialogNode.id}
          page={moveDialogNode}
          tree={tree}
          pending={pageMutations.movePending}
          onMove={(id, payload) => pageMutations.movePage(id, payload)}
          onClose={() => setMoveDialogPageId(null)}
        />
      )}

      {notebookEditOpen && (
        <NotebookFormModal
          key={`edit-${notebook.id}`}
          mode="edit"
          initialTitle={notebook.title}
          initialDescription={notebook.description ?? ''}
          initialIcon={notebook.icon ?? ''}
          pending={updateNotebookMutation.isPending}
          error={updateNotebookMutation.error}
          onSubmit={({ title, description, icon }) =>
            updateNotebookMutation.mutate({ title, description, icon })
          }
          onReload={() => {
            setNotebookEditOpen(false);
            invalidateNotebook();
          }}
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
            queryClient.removeQueries({
              queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug],
            });
            const nextBase = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(nextSlug)}`;
            const target = pageSlug ? `${nextBase}/${encodeURIComponent(pageSlug)}` : nextBase;
            void navigate(target, { replace: true });
          }}
        />
      )}

      {confirmPublishNotebook && (
        <ConfirmModal
          title={t('notebooks.publishTitle')}
          subtitle={notebook.title}
          body={<p className="text-sm text-ink">{t('notebooks.confirmPublish')}</p>}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.publishAction')}
          pending={visibilityMutation.isPending}
          onCancel={() => setConfirmPublishNotebook(false)}
          onConfirm={() => {
            setConfirmPublishNotebook(false);
            visibilityMutation.mutate('public');
          }}
        />
      )}

      {confirmTrashNotebook && (
        <ConfirmModal
          title={t('notebooks.trash')}
          subtitle={notebook.title}
          body={<p className="text-sm text-ink">{t('notebooks.confirmTrash')}</p>}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.confirm')}
          confirmTone="danger"
          pending={trashNotebookMutation.isPending}
          onCancel={() => setConfirmTrashNotebook(false)}
          onConfirm={() => trashNotebookMutation.mutate()}
        />
      )}

      {trashConfirmState && (
        <ConfirmModal
          title={t('pages.trash')}
          subtitle={trashConfirmState.title}
          body={
            <p className="text-sm text-ink">
              {trashConfirmState.descendantCount === 1
                ? t('pages.confirmTrashBranchOne')
                : t('pages.confirmTrashBranch', { count: trashConfirmState.descendantCount })}
            </p>
          }
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.confirm')}
          confirmTone="danger"
          pending={pageMutations.trashMutation.isPending}
          onCancel={() => setTrashConfirmState(null)}
          onConfirm={() => pageMutations.trashMutation.mutate(trashConfirmState.id)}
        />
      )}

      {trashOpen && (
        <PageTrashModal
          notebookId={notebook.id}
          notebookTitle={notebook.title}
          onClose={() => setTrashOpen(false)}
          onRestored={() => {
            if (notebookId) {
              void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'tree'] });
              void queryClient.invalidateQueries({ queryKey: ['notes-search', notebookId] });
            }
            invalidateNotebooks();
          }}
        />
      )}
    </div>
  );
}
