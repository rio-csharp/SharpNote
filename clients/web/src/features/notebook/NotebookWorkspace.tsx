import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import {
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
import {
  clearAccessRevoked,
  evictNotebookCaches,
  invalidateAiWorkspaceMutated,
  invalidatePageContentUpdated,
  isAccessRejectionError,
  isAccessRevoked,
  markAccessRevoked,
  pageKeys,
} from '@core/query/notebook-cache';
import { useTranslator } from '@core/i18n/translator';
import { notebookApi } from '@core/notebooks/notebook-api';
import type { PanelMode } from '@core/notebooks/NotebookPanel';
import { pageApi, type PageTreeNode } from '@core/pages/page-api';
import { deleteCachedPage } from '@core/pages/page-cache';
import type { SearchNoteHit } from '@core/search/search-api';
import { HeaderControls } from '@core/ui/HeaderControls';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { AccessCodeGate } from './AccessCodeGate';
import type { OutlineItem } from './editor/block-adapter';
import type { EditorHeaderState } from './editor/EditorHeaderActions';
import type { PageEditorHandle } from './editor/PageEditor';
import {
  collectParentIds,
  countDescendants,
  filterPageTree,
  findNodeById,
} from './page-tree-utils';
import { PanelResizer } from './PanelResizer';
import { RightPanel } from './RightPanel';
import { useNotebookAccess } from './use-notebook-access';
import { usePageMutations } from './use-page-mutations';
import { usePageNavigation } from './use-page-navigation';
import { usePagePrefetch } from './use-page-prefetch';
import {
  DEFAULT_RIGHT_PANEL_WIDTH,
  DEFAULT_SIDEBAR_WIDTH,
  MAX_RIGHT_PANEL_WIDTH,
  MAX_SIDEBAR_WIDTH,
  MIN_RIGHT_PANEL_WIDTH,
  MIN_SIDEBAR_WIDTH,
  useWorkspaceLayout,
} from './use-workspace-layout';
import { WorkspaceDialogs, type TrashConfirmState } from './WorkspaceDialogs';
import { WorkspaceHeader } from './WorkspaceHeader';
import { WorkspacePageContent } from './WorkspacePageContent';
import { WorkspaceSidebar } from './WorkspaceSidebar';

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

  const userId = user?.id ?? null;
  const baseUrl = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(notebookSlug)}`;

  const {
    accessCode,
    accessCodeRef,
    codeEpoch,
    notebookQueryKey,
    notebookQuery,
    handleUnlocked,
    handleForgetCode,
    clearInvalidAccessCode,
  } = useNotebookAccess({ userName, notebookSlug, userId, isAuthenticated });

  const layout = useWorkspaceLayout();

  const [confirmPublishNotebook, setConfirmPublishNotebook] = useState(false);
  const [expandedIds, setExpandedIds] = useState<Set<string>>(() => new Set());
  const [autoExpandedForPageId, setAutoExpandedForPageId] = useState<string | null>(null);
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
  const [trashConfirmState, setTrashConfirmState] = useState<TrashConfirmState | null>(null);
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

  const notebook = notebookQuery.data ?? null;
  const notebookId = notebook?.id ?? null;
  const isOwner = notebook?.accessKind === 'owner';
  const canWrite = isOwner;
  const canManage = isOwner;

  const treeQueryKey = useMemo(
    () => pageKeys.tree(notebookId, userId, codeEpoch),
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
          clearInvalidAccessCode(notebookId);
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
    orderedPages,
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

  usePagePrefetch({
    notebookId,
    userId,
    accessCodeRef,
    codeEpoch,
    orderedPages,
    activePageId: pageId,
    isEditing: Boolean(editorHeaderState?.isEditing),
  });

  const currentPageContextKey = `page:${notebookId ?? ''}:${pageId ?? ''}:${userId ?? 'anon'}:${codeEpoch}`;

  const pageQuery = useQuery({
    queryKey: pageKeys.detail(notebookId, pageId, userId, codeEpoch),
    queryFn: async ({ signal }) => {
      try {
        return await pageApi.get(pageId!, accessCodeRef.current, signal);
      } catch (error) {
        if (notebookId && pageId && isAccessRejectionError(error)) {
          void deleteCachedPage(userId, notebookId, pageId);
        }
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

  const pageAccessRejected = pageQuery.isError && isAccessRejectionError(pageQuery.error);
  if (pageAccessRejected) {
    markAccessRevoked(currentPageContextKey);
  } else if (pageQuery.isSuccess && pageQuery.fetchStatus === 'idle') {
    clearAccessRevoked(currentPageContextKey);
  }
  const pageRevoked = pageAccessRejected || isAccessRevoked(currentPageContextKey);

  const activePage = pageRevoked ? null : (pageQuery.data ?? null);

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

  function handlePageContentUpdated(): void {
    if (notebookId) {
      invalidatePageContentUpdated(queryClient, notebookId, activePage?.id ?? null, userId);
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
      await deleteCachedPage(userId, notebookId, activePage.id);
      await Promise.all([
        pageQuery.refetch(),
        queryClient.refetchQueries({ queryKey: pageKeys.blocksByPage(notebookId, activePage.id) }),
      ]);
    } finally {
      setPageRefreshing(false);
    }
  }

  function handleAiWorkspaceMutated(): void {
    invalidateAiWorkspaceMutated(queryClient, notebookId, notebookQueryKey);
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
        evictNotebookCaches(queryClient, notebookId);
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
    if (!notebook) return;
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

  function handleCopyCanonicalLink(node: PageTreeNode): void {
    const url = `${window.location.origin}${baseUrl}/${encodeURIComponent(node.slug)}`;
    void navigator.clipboard?.writeText(url).catch(() => undefined);
  }

  function handleTrashRequest(node: PageTreeNode): void {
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

  const pageNotFound =
    (pageId === null && treeQuery.isSuccess && !treeQuery.isFetching) ||
    (pageQuery.error instanceof HttpError && pageQuery.error.status === 404);
  const visibleOutline = outlineState.pageId === activePage?.id ? outlineState.items : [];

  const sidebarContent = (
    <WorkspaceSidebar
      notebook={notebook}
      userName={userName}
      notebookSlug={notebookSlug}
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
      onCloseMobileSidebar={() => layout.setMobileSidebarOpen(false)}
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
      onForgetCode={() => handleForgetCode(notebookId)}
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

  return (
    <div
      className="flex h-dvh w-full overflow-hidden"
      onClickCapture={handleWorkspaceClickCapture}
    >
      {layout.leftOpen && (
        <>
          <aside
            aria-label={t('pages.sidebar')}
            style={{ width: layout.sidebarWidth, maxWidth: '40vw' }}
            className="hidden shrink-0 flex-col border-r border-line-strong/30 bg-card/65 backdrop-blur-md lg:flex"
          >
            {sidebarContent}
          </aside>
          <PanelResizer
            label={t('pages.resizeSidebar')}
            value={layout.sidebarWidth}
            min={MIN_SIDEBAR_WIDTH}
            max={MAX_SIDEBAR_WIDTH}
            defaultValue={DEFAULT_SIDEBAR_WIDTH}
            onChange={layout.setSidebarWidth}
            onCommit={layout.commitSidebarWidth}
            className="hidden lg:flex"
          />
        </>
      )}

      {layout.mobileSidebarOpen && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label={t('pages.sidebar')}
          className="fixed inset-0 z-40 flex lg:hidden"
          onKeyDown={(event) => {
            if (event.key === 'Escape') {
              event.preventDefault();
              layout.setMobileSidebarOpen(false);
            }
          }}
        >
          <button
            type="button"
            aria-label={t('pages.closeSidebar')}
            className="fixed inset-0 bg-black/40 backdrop-blur-xs"
            onClick={() => layout.setMobileSidebarOpen(false)}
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
          leftOpen={layout.leftOpen}
          rightOpen={layout.rightOpen}
          mobileRightOpen={layout.mobileRightOpen}
          fullWidth={layout.fullWidth}
          pageRefreshing={pageRefreshing}
          editorHeaderState={editorHeaderState}
          onRefreshPage={() => void handleRefreshPage()}
          onOpenSearch={() => setSearchModalOpen(true)}
          onOpenMobileSidebar={() => layout.setMobileSidebarOpen(true)}
          onToggleLeftSidebar={() => layout.setLeftOpen((open) => !open)}
          onToggleFullWidth={layout.toggleFullWidth}
          onOpenMobileRightPanel={() => layout.setMobileRightOpen(true)}
          onToggleRightPanel={() => layout.setRightOpen((open) => !open)}
        />

        <WorkspacePageContent
          baseUrl={baseUrl}
          pageSlug={pageSlug}
          pageId={pageId}
          activePage={activePage}
          activeTreeNode={activeTreeNode}
          prevPage={resolvedPrevPage}
          nextPage={resolvedNextPage}
          fullWidth={layout.fullWidth}
          canWrite={canWrite}
          accessCode={accessCode}
          codeEpoch={codeEpoch}
          isEditing={Boolean(editorHeaderState?.isEditing)}
          actionError={actionError}
          pagePending={pageQuery.isPending}
          pageHasError={pageQuery.isError}
          pageNotFound={pageNotFound}
          pageError={pageQuery.error}
          treeError={treeQuery.error}
          treeHasError={treeQuery.isError}
          locationRevealBlockId={locationRevealBlockId}
          editorRef={editorRef}
          onRetryPage={() => void (pageId ? pageQuery : treeQuery).refetch()}
          onHeaderStateChange={setEditorHeaderState}
          onRevealHandled={handleRevealHandled}
          onPageUpdated={handlePageContentUpdated}
          onOutlineChange={handleOutlineChange}
          onDirtyChange={setEditorDirty}
        />
      </div>

      {layout.rightOpen && (
        <>
          <PanelResizer
            label={t('pages.resizeRightPanel')}
            value={layout.rightPanelWidth}
            min={MIN_RIGHT_PANEL_WIDTH}
            max={MAX_RIGHT_PANEL_WIDTH}
            defaultValue={DEFAULT_RIGHT_PANEL_WIDTH}
            direction={-1}
            onChange={layout.setRightPanelWidth}
            onCommit={layout.commitRightPanelWidth}
            className="hidden md:flex"
          />
          <aside
            aria-label={t('pages.toggleRightPanel')}
            style={{ width: layout.rightPanelWidth, maxWidth: '40vw' }}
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

      {layout.mobileRightOpen && (
        <div
          role="dialog"
          aria-modal="true"
          aria-label={t('pages.toggleRightPanel')}
          className="fixed inset-0 z-40 flex justify-end md:hidden"
          onKeyDown={(event) => {
            if (event.key === 'Escape') {
              event.preventDefault();
              layout.setMobileRightOpen(false);
            }
          }}
        >
          <button
            type="button"
            aria-label={t('notebooks.close')}
            className="fixed inset-0 bg-black/40 backdrop-blur-xs"
            onClick={() => layout.setMobileRightOpen(false)}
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
              onClose={() => layout.setMobileRightOpen(false)}
            />
          </aside>
        </div>
      )}

      <WorkspaceDialogs
        notebook={notebook}
        accessCode={accessCode}
        codeEpoch={codeEpoch}
        isAuthenticated={isAuthenticated}
        tree={tree}
        pendingNavHref={pendingNavHref}
        onCancelPendingNav={() => {
          setPendingNavHref(null);
          setPendingNavState(null);
        }}
        onConfirmPendingNav={() => {
          editorRef.current?.discardDraft();
          const target = pendingNavHref!;
          const nextState = pendingNavState;
          setPendingNavHref(null);
          setPendingNavState(null);
          setEditorDirty(false);
          void navigate(target, nextState ? { state: nextState } : undefined);
        }}
        searchModalOpen={searchModalOpen}
        onSelectSearchHit={handleSelectSearchHit}
        onCloseSearchModal={() => setSearchModalOpen(false)}
        slugDialogNode={slugDialogNode}
        slugPending={pageMutations.slugMutation.isPending}
        slugError={pageMutations.slugMutation.error}
        onSubmitSlug={(payload) => pageMutations.slugMutation.mutate(payload)}
        onCloseSlugDialog={() => setSlugDialogNode(null)}
        moveDialogNode={moveDialogNode}
        movePending={pageMutations.movePending}
        onMovePage={(id, payload) => pageMutations.movePage(id, payload)}
        onCloseMoveDialog={() => setMoveDialogPageId(null)}
        notebookEditOpen={notebookEditOpen}
        updateNotebookPending={updateNotebookMutation.isPending}
        updateNotebookError={updateNotebookMutation.error}
        onSubmitNotebookEdit={(payload) => updateNotebookMutation.mutate(payload)}
        onReloadNotebookEdit={() => {
          setNotebookEditOpen(false);
          invalidateNotebook();
        }}
        onCloseNotebookEdit={() => setNotebookEditOpen(false)}
        notebookPanelMode={notebookPanelMode}
        onCloseNotebookPanel={() => setNotebookPanelMode(null)}
        onNotebookChanged={invalidateNotebook}
        onNotebookRenamed={(nextSlug) => {
          queryClient.removeQueries({
            queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug],
          });
          const nextBase = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(nextSlug)}`;
          const target = pageSlug ? `${nextBase}/${encodeURIComponent(pageSlug)}` : nextBase;
          void navigate(target, { replace: true });
        }}
        confirmPublishNotebook={confirmPublishNotebook}
        visibilityPending={visibilityMutation.isPending}
        onCancelPublishNotebook={() => setConfirmPublishNotebook(false)}
        onConfirmPublishNotebook={() => {
          setConfirmPublishNotebook(false);
          visibilityMutation.mutate('public');
        }}
        confirmTrashNotebook={confirmTrashNotebook}
        trashNotebookPending={trashNotebookMutation.isPending}
        onCancelTrashNotebook={() => setConfirmTrashNotebook(false)}
        onConfirmTrashNotebook={() => trashNotebookMutation.mutate()}
        trashConfirmState={trashConfirmState}
        trashPagePending={pageMutations.trashMutation.isPending}
        onCancelTrashPage={() => setTrashConfirmState(null)}
        onConfirmTrashPage={(id) => pageMutations.trashMutation.mutate(id)}
        trashOpen={trashOpen}
        onCloseTrashModal={() => setTrashOpen(false)}
        onTrashRestored={() => {
          if (notebookId) {
            void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'tree'] });
            void queryClient.invalidateQueries({ queryKey: ['notes-search', notebookId] });
          }
          invalidateNotebooks();
        }}
      />
    </div>
  );
}
