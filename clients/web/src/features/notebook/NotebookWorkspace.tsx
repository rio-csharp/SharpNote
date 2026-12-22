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
import {
  pageApi,
  type MovePageRequest,
  type PageKind,
  type PageTreeNode,
} from '@core/pages/page-api';
import { SearchModal } from '@core/search/SearchModal';
import type { SearchNoteHit } from '@core/search/search-api';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { HeaderControls } from '@core/ui/HeaderControls';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { AccessCodeGate } from './AccessCodeGate';
import type { OutlineItem } from './editor/block-adapter';
import type { EditorHeaderState } from './editor/EditorHeaderActions';
import type { PageEditorHandle } from './editor/PageEditor';
import { PageFormModal, type PageModalState } from './PageFormModal';
import { PageTrashModal } from './PageTrashModal';
import {
  collectParentIds,
  filterPageTree,
  findFirstDocument,
  findNodeBySlug,
  findPathById,
  flattenDocuments,
} from './page-tree-utils';
import { PanelResizer } from './PanelResizer';
import { RightPanel } from './RightPanel';
import { WorkspaceHeader } from './WorkspaceHeader';
import { WorkspaceSidebar } from './WorkspaceSidebar';

const LazyPageEditor = lazy(() =>
  import('./editor/PageEditor').then((module) => ({ default: module.PageEditor })),
);

const WIDTH_STORAGE_KEY = 'sharpnote.pageWidth';
const LAST_PAGE_STORAGE_PREFIX = 'sharpnote.lastPage:';

function lastPageKey(userName: string, notebookSlug: string): string {
  return `${LAST_PAGE_STORAGE_PREFIX}${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}`;
}

function readLastPageSlug(userName: string, notebookSlug: string): string | null {
  try {
    return localStorage.getItem(lastPageKey(userName, notebookSlug));
  } catch {
    return null;
  }
}

function rememberLastPageSlug(userName: string, notebookSlug: string, slug: string): void {
  try {
    localStorage.setItem(lastPageKey(userName, notebookSlug), slug);
  } catch {
    // Ignore storage errors in restricted contexts.
  }
}

function clearLastPageSlug(userName: string, notebookSlug: string): void {
  try {
    localStorage.removeItem(lastPageKey(userName, notebookSlug));
  } catch {
    // Ignore storage errors in restricted contexts.
  }
}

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

const SIDEBAR_WIDTH_STORAGE_KEY = 'sharpnote.sidebarWidth';
const RIGHT_PANEL_WIDTH_STORAGE_KEY = 'sharpnote.rightPanelWidth';
const DEFAULT_SIDEBAR_WIDTH = 256;
const DEFAULT_RIGHT_PANEL_WIDTH = 288;
const MIN_SIDEBAR_WIDTH = 200;
const MAX_SIDEBAR_WIDTH = 480;
const MIN_RIGHT_PANEL_WIDTH = 240;
const MAX_RIGHT_PANEL_WIDTH = 560;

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
  const [showArchived, setShowArchived] = useState(false);

  const [notebookMenuOpen, setNotebookMenuOpen] = useState(false);
  const [notebookPanelMode, setNotebookPanelMode] = useState<PanelMode | null>(null);
  const [notebookEditOpen, setNotebookEditOpen] = useState(false);
  const [confirmTrashNotebook, setConfirmTrashNotebook] = useState(false);

  const [modalState, setModalState] = useState<PageModalState | null>(null);
  const [trashOpen, setTrashOpen] = useState(false);
  const [trashConfirmNode, setTrashConfirmNode] = useState<PageTreeNode | null>(null);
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

  const treeQuery = useQuery({
    queryKey: ['pages', notebookId, 'tree', userId, codeEpoch],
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

  const visibleTree = useMemo(
    () => filterPageTree(tree, { search, showArchived }),
    [tree, search, showArchived],
  );

  const activeTreeNode = useMemo(
    () => (pageSlug ? findNodeBySlug(tree, pageSlug) : null),
    [tree, pageSlug],
  );

  const [renamingPage, setRenamingPage] = useState<{
    id: string;
    from: string;
    to: string;
  } | null>(null);
  if (
    renamingPage &&
    ((pageSlug !== renamingPage.from && pageSlug !== renamingPage.to) ||
      (pageSlug === renamingPage.to && activeTreeNode?.id === renamingPage.id))
  ) {
    setRenamingPage(null);
  }
  const pageId = activeTreeNode?.id ?? renamingPage?.id ?? null;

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

  useEffect(() => {
    if (activeTreeNode?.kind === 'document' && pageSlug === activeTreeNode.slug) {
      rememberLastPageSlug(userName, notebookSlug, activeTreeNode.slug);
    }
  }, [activeTreeNode, pageSlug, userName, notebookSlug]);

  useEffect(() => {
    if (pageSlug !== null || !treeQuery.isSuccess || treeQuery.isFetching) {
      return;
    }
    const storedSlug = readLastPageSlug(userName, notebookSlug);
    const storedNode = storedSlug ? findNodeBySlug(tree, storedSlug) : null;
    const target =
      storedNode?.kind === 'document' && (showArchived || !storedNode.isArchived)
        ? storedNode
        : findFirstDocument(tree, { includeArchived: showArchived });
    if (target) {
      void navigate(`${baseUrl}/${encodeURIComponent(target.slug)}`, { replace: true });
    }
  }, [
    pageSlug,
    treeQuery.isSuccess,
    treeQuery.isFetching,
    tree,
    showArchived,
    userName,
    notebookSlug,
    baseUrl,
    navigate,
  ]);

  const orderedDocuments = useMemo(
    () =>
      flattenDocuments(tree, {
        includeArchived: showArchived || (activePage?.isArchived ?? false),
      }),
    [tree, showArchived, activePage?.isArchived],
  );

  const { prevPage, nextPage } = useMemo(() => {
    if (activePage?.kind !== 'document') {
      return { prevPage: null, nextPage: null };
    }
    const index = orderedDocuments.findIndex((doc) => doc.id === activePage.id);
    if (index === -1) {
      return { prevPage: null, nextPage: null };
    }
    return {
      prevPage: index > 0 ? orderedDocuments[index - 1] : null,
      nextPage: index < orderedDocuments.length - 1 ? orderedDocuments[index + 1] : null,
    };
  }, [activePage, orderedDocuments]);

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
      void queryClient.invalidateQueries({ queryKey: ['notes-search'] });
    }
  }

  function invalidateNotebooks(): void {
    void queryClient.invalidateQueries({ queryKey: ['notebooks'] });
    void queryClient.invalidateQueries({ queryKey: ['notes-search'] });
  }

  function invalidateNotebook(): void {
    void queryClient.invalidateQueries({ queryKey: notebookQueryKey });
    invalidateNotebooks();
  }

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
      if (wasActive && pageSlug) {
        rememberLastPageSlug(userName, notebookSlug, updated.slug);
        setRenamingPage({ id: updated.id, from: pageSlug, to: updated.slug });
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
        clearLastPageSlug(userName, notebookSlug);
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
      showArchived={showArchived}
      notebookMenuOpen={notebookMenuOpen}
      mutationPending={mutationPending}
      treePending={treeQuery.isPending}
      treeError={treeQuery.isError ? treeQuery.error : null}
      tree={tree}
      visibleTree={visibleTree}
      activePageId={activePage?.id ?? activeTreeNode?.id ?? null}
      expandedIds={effectiveExpandedIds}
      onCloseMobileSidebar={() => setMobileSidebarOpen(false)}
      onToggleNotebookMenu={() => setNotebookMenuOpen((open) => !open)}
      onCloseNotebookMenu={() => setNotebookMenuOpen(false)}
      onCreateRoot={(kind) =>
        openModal({
          mode: 'create',
          parentId: null,
          parentTitle: null,
          initialKind: kind,
        })
      }
      onToggleShowArchived={() => setShowArchived((current) => !current)}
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
      onCreateChild={(node) =>
        openModal({
          mode: 'create',
          parentId: node.id,
          parentTitle: node.title,
          initialKind: 'document',
        })
      }
      onEditPage={(node) =>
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
      onTrashPage={(node) => setTrashConfirmNode(node)}
      onMovePage={(pageId, move) => moveMutation.mutate({ pageId, move })}
    />
  );

  const visibleOutline =
    activePage?.kind === 'document' && outlineState.pageId === activePage.id
      ? outlineState.items
      : [];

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
          breadcrumbs={breadcrumbs}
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
          {!fullWidth &&
            activePage?.kind === 'document' &&
            !editorHeaderState?.isEditing &&
            prevPage && (
              <Link
                to={`${baseUrl}/${encodeURIComponent(prevPage.slug)}`}
                aria-label={`${t('pages.prevPage')}: ${prevPage.title}`}
                title={`${t('pages.prevPage')}: ${prevPage.title}`}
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

          {!fullWidth &&
            activePage?.kind === 'document' &&
            !editorHeaderState?.isEditing &&
            nextPage && (
              <Link
                to={`${baseUrl}/${encodeURIComponent(nextPage.slug)}`}
                aria-label={`${t('pages.nextPage')}: ${nextPage.title}`}
                title={`${t('pages.nextPage')}: ${nextPage.title}`}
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
                {activePage.kind === 'document' && (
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
                      onHeaderStateChange={setEditorHeaderState}
                      initialRevealBlockId={locationRevealBlockId}
                      onRevealHandled={handleRevealHandled}
                      onPageUpdated={invalidatePages}
                      onOutlineChange={handleOutlineChange}
                      onDirtyChange={setEditorDirty}
                    />
                  </Suspense>
                )}

                {activePage.kind === 'document' &&
                  !editorHeaderState?.isEditing &&
                  Boolean(prevPage ?? nextPage) && (
                    <nav
                      aria-label={`${t('pages.prevPage')} / ${t('pages.nextPage')}`}
                      className={`mt-auto grid grid-cols-2 gap-3 border-t border-ink/8 pt-5 pb-8 ${fullWidth ? '' : 'md:hidden'}`}
                    >
                      {prevPage ? (
                        <Link
                          to={`${baseUrl}/${encodeURIComponent(prevPage.slug)}`}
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
                            <span className="text-[0.6875rem] text-muted">
                              {t('pages.prevPage')}
                            </span>
                            <span className="truncate text-sm font-medium text-ink">
                              {prevPage.title}
                            </span>
                          </span>
                        </Link>
                      ) : (
                        <div />
                      )}

                      {nextPage ? (
                        <Link
                          to={`${baseUrl}/${encodeURIComponent(nextPage.slug)}`}
                          className="group flex min-w-0 items-center justify-end gap-2.5 rounded-xl border border-line-strong/30 bg-card/60 px-3.5 py-2.5 text-right transition-colors hover:bg-card"
                        >
                          <span className="flex min-w-0 flex-col">
                            <span className="text-[0.6875rem] text-muted">
                              {t('pages.nextPage')}
                            </span>
                            <span className="truncate text-sm font-medium text-ink">
                              {nextPage.title}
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
            queryClient.removeQueries({ queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug] });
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

      {trashConfirmNode && (
        <ConfirmModal
          title={t('pages.trash')}
          subtitle={trashConfirmNode.title}
          body={<p className="text-sm text-ink">{t('pages.confirmTrash')}</p>}
          cancelLabel={t('notebooks.cancel')}
          confirmLabel={t('notebooks.confirm')}
          confirmTone="danger"
          pending={trashMutation.isPending}
          onCancel={() => setTrashConfirmNode(null)}
          onConfirm={() => trashMutation.mutate(trashConfirmNode.id)}
        />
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
