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
import { pageApi, type PageTreeNode } from '@core/pages/page-api';
import { deleteCachedPage } from '@core/pages/page-cache';
import type { SearchNoteHit } from '@core/search/search-api';
import { HeaderControls } from '@core/ui/HeaderControls';
import { MobileDrawer } from '@core/ui/MobileDrawer';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { AccessCodeGate } from './AccessCodeGate';
import type { OutlineItem } from './editor/block-adapter';
import type { EditorHeaderState } from './editor/EditorHeaderActions';
import type { PageEditorHandle } from './editor/PageEditor';
import { PageTreeActionsContext } from './page-tree-context';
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
import { WorkspaceDialogs, type WorkspaceDialogState } from './WorkspaceDialogs';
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

  const [expandedIds, setExpandedIds] = useState<Set<string>>(() => new Set());
  const [autoExpandedForPageId, setAutoExpandedForPageId] = useState<string | null>(null);
  const [pageRefreshing, setPageRefreshing] = useState(false);
  const [search, setSearch] = useState('');
  const [notebookMenuOpen, setNotebookMenuOpen] = useState(false);

  const [inlineCreateParentId, setInlineCreateParentId] = useState<string | null | undefined>(
    undefined,
  );
  const [inlineRenameId, setInlineRenameId] = useState<string | null>(null);
  const [activeDialog, setActiveDialog] = useState<WorkspaceDialogState>(null);
  const [actionError, setActionError] = useState<unknown>(null);

  const [outlineState, setOutlineState] = useState<{
    pageId: string | null;
    items: OutlineItem[];
  }>({ pageId: null, items: [] });
  const [editorHeaderState, setEditorHeaderState] = useState<EditorHeaderState | null>(null);
  const [editorDirty, setEditorDirty] = useState(false);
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
        setActiveDialog((current) => current ?? { kind: 'search' });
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

  const closeDialogIfKind = useCallback(
    (kind: NonNullable<WorkspaceDialogState>['kind']) => {
      setActiveDialog((current) => (current?.kind === kind ? null : current));
    },
    [],
  );

  const pageMutations = usePageMutations({
    notebookId,
    treeQueryKey,
    baseUrl,
    pageSlug,
    activePage,
    tree,
    editorDirty,
    onPendingNavHref: (href) => setActiveDialog({ kind: 'pending-nav', href, state: null }),
    onExpandParent: expandParent,
    onCloseSlugDialog: () => closeDialogIfKind('slug'),
    onCloseMoveDialog: () => closeDialogIfKind('move'),
    onCloseTrashConfirm: () => closeDialogIfKind('confirm-trash-page'),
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
      closeDialogIfKind('notebook-edit');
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
      closeDialogIfKind('confirm-trash-notebook');
      if (notebookId) {
        evictNotebookCaches(queryClient, notebookId);
      }
      queryClient.removeQueries({ queryKey: notebookQueryKey });
      invalidateNotebooks();
      void navigate('/', { replace: true });
    },
    onError: (error) => {
      closeDialogIfKind('confirm-trash-notebook');
      setActionError(error);
    },
  });

  const inlinePending =
    pageMutations.createMutation.isPending || pageMutations.renameMutation.isPending;
  const mutationPending = visibilityMutation.isPending || trashNotebookMutation.isPending;

  function openNotebookEdit(): void {
    if (!notebook) return;
    setNotebookMenuOpen(false);
    updateNotebookMutation.reset();
    setActiveDialog({ kind: 'notebook-edit' });
  }

  const toggleExpand = useCallback((id: string): void => {
    setExpandedIds((current) => {
      const next = new Set(current);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  }, []);

  const handleCopyCanonicalLink = useCallback(
    (node: PageTreeNode): void => {
      const url = `${window.location.origin}${baseUrl}/${encodeURIComponent(node.slug)}`;
      void navigator.clipboard?.writeText(url).catch(() => undefined);
    },
    [baseUrl],
  );

  const { mutate: mutateTrashPage } = pageMutations.trashMutation;
  const handleTrashRequest = useCallback(
    (node: PageTreeNode): void => {
      const fullNode = findNodeById(tree, node.id) ?? node;
      const descendantCount = countDescendants(fullNode);
      if (descendantCount === 0) {
        mutateTrashPage(fullNode.id);
        return;
      }
      setActiveDialog({
        kind: 'confirm-trash-page',
        target: {
          id: fullNode.id,
          title: fullNode.title,
          descendantCount,
        },
      });
    },
    [mutateTrashPage, tree],
  );

  function handleSelectOutline(item: OutlineItem): void {
    editorRef.current?.revealBlock(item.id);
  }

  function handleSelectSearchHit(hit: SearchNoteHit): void {
    setActiveDialog(null);
    const targetUrl = `/n/${encodeURIComponent(hit.ownerUserName)}/${encodeURIComponent(hit.notebookSlug)}/${encodeURIComponent(hit.pageSlug)}`;
    if (activePage?.id === hit.pageId && notebook?.id === hit.notebookId) {
      if (hit.blockId) {
        editorRef.current?.revealBlock(hit.blockId);
      }
      return;
    }
    const nextState = hit.blockId ? { revealBlockId: hit.blockId } : null;
    if (editorDirty) {
      setActiveDialog({ kind: 'pending-nav', href: targetUrl, state: nextState });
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
    setActiveDialog({ kind: 'pending-nav', href, state: null });
  }

  const notebookNotFound =
    notebookQuery.isError &&
    notebookQuery.error instanceof HttpError &&
    notebookQuery.error.status === 404;

  const { setMobileSidebarOpen } = layout;
  const {
    createMutation: { mutate: mutateCreatePage },
    renameMutation: { mutate: mutateRenamePage },
    iconMutation: { mutate: mutatePageIcon },
    slugMutation: { reset: resetSlugMutation },
    movePending,
    movePage,
  } = pageMutations;

  const pageTreeActions = useMemo(
    () => ({
      userName,
      notebookSlug,
      canWrite,
      busy: mutationPending || inlinePending,
      movePending,
      inlineCreateParentId,
      inlineRenameId,
      onToggleExpand: toggleExpand,
      onSelectPage: () => setMobileSidebarOpen(false),
      onStartCreateChild: (node: PageTreeNode) => {
        if (inlinePending) return;
        setInlineRenameId(null);
        setExpandedIds((current) => new Set(current).add(node.id));
        setInlineCreateParentId(node.id);
      },
      onCommitInlineCreate: (parentId: string | null, title: string, onError: () => void) => {
        mutateCreatePage(
          { title, parentId },
          { onSuccess: () => setInlineCreateParentId(undefined), onError },
        );
      },
      onCancelInlineCreate: () => setInlineCreateParentId(undefined),
      onStartRename: (id: string) => {
        if (inlinePending) return;
        setInlineCreateParentId(undefined);
        setInlineRenameId(id);
      },
      onCommitRename: (id: string, title: string, onError: () => void) => {
        mutateRenamePage(
          { pageId: id, value: title },
          { onSuccess: () => setInlineRenameId(null), onError },
        );
      },
      onCancelRename: () => setInlineRenameId(null),
      onCommitIcon: (id: string, icon: string | null) =>
        mutatePageIcon({ pageId: id, value: icon }),
      onOpenMove: (node: PageTreeNode) => setActiveDialog({ kind: 'move', pageId: node.id }),
      onChangeSlug: (node: PageTreeNode) => {
        resetSlugMutation();
        setActiveDialog({ kind: 'slug', node });
      },
      onCopyLink: handleCopyCanonicalLink,
      onTrash: handleTrashRequest,
      onMove: movePage,
    }),
    [
      userName,
      notebookSlug,
      canWrite,
      mutationPending,
      inlinePending,
      movePending,
      inlineCreateParentId,
      inlineRenameId,
      toggleExpand,
      setMobileSidebarOpen,
      mutateCreatePage,
      mutateRenamePage,
      mutatePageIcon,
      resetSlugMutation,
      handleCopyCanonicalLink,
      handleTrashRequest,
      movePage,
    ],
  );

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
    <PageTreeActionsContext.Provider value={pageTreeActions}>
      <WorkspaceSidebar
        notebook={notebook}
        canManage={canManage}
        isOwner={isOwner}
        search={search}
        isSearching={isSearching}
        notebookMenuOpen={notebookMenuOpen}
        treePending={treeQuery.isPending}
        treeError={treeQuery.isError ? treeQuery.error : null}
        treeRefreshing={treeQuery.isFetching}
        tree={tree}
        visibleTree={visibleTree}
        activePageId={activePage?.id ?? activeTreeNode?.id ?? null}
        expandedIds={effectiveExpandedIds}
        onCloseMobileSidebar={() => layout.setMobileSidebarOpen(false)}
        onToggleNotebookMenu={() => setNotebookMenuOpen((open) => !open)}
        onCloseNotebookMenu={() => setNotebookMenuOpen(false)}
        onStartCreateRoot={() => {
          if (inlinePending) return;
          setInlineRenameId(null);
          setInlineCreateParentId(null);
        }}
        onOpenTrash={() => setActiveDialog({ kind: 'trash-list' })}
        onOpenNotebookEdit={openNotebookEdit}
        onOpenNotebookPanel={(mode) => setActiveDialog({ kind: 'notebook-panel', mode })}
        onToggleVisibility={() => {
          if (notebook.visibility === 'public') {
            visibilityMutation.mutate('private');
          } else {
            setActiveDialog({ kind: 'confirm-publish' });
          }
        }}
        onConfirmTrashNotebook={() => setActiveDialog({ kind: 'confirm-trash-notebook' })}
        onSearchChange={setSearch}
        onForgetCode={() => handleForgetCode(notebookId)}
        onRefreshTree={() => void treeQuery.refetch()}
      />
    </PageTreeActionsContext.Provider>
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
        <MobileDrawer
          side="left"
          label={t('pages.sidebar')}
          closeAt="(min-width: 64rem)"
          onClose={() => layout.setMobileSidebarOpen(false)}
        >
          {sidebarContent}
        </MobileDrawer>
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
          onOpenSearch={() => setActiveDialog({ kind: 'search' })}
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
        <MobileDrawer
          side="right"
          label={t('pages.toggleRightPanel')}
          closeAt="(min-width: 48rem)"
          onClose={() => layout.setMobileRightOpen(false)}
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
        </MobileDrawer>
      )}

      <WorkspaceDialogs
        dialog={activeDialog}
        onClose={() => setActiveDialog(null)}
        notebook={notebook}
        accessCode={accessCode}
        codeEpoch={codeEpoch}
        isAuthenticated={isAuthenticated}
        tree={tree}
        actions={{
          onConfirmPendingNav: (href, state) => {
            editorRef.current?.discardDraft();
            setActiveDialog(null);
            setEditorDirty(false);
            void navigate(href, state ? { state } : undefined);
          },
          onSelectSearchHit: handleSelectSearchHit,
          slugPending: pageMutations.slugMutation.isPending,
          slugError: pageMutations.slugMutation.error,
          onSubmitSlug: (payload) => pageMutations.slugMutation.mutate(payload),
          movePending: pageMutations.movePending,
          onMovePage: pageMutations.movePage,
          updateNotebookPending: updateNotebookMutation.isPending,
          updateNotebookError: updateNotebookMutation.error,
          onSubmitNotebookEdit: (payload) => updateNotebookMutation.mutate(payload),
          onReloadNotebookEdit: () => {
            setActiveDialog(null);
            invalidateNotebook();
          },
          onNotebookChanged: invalidateNotebook,
          onNotebookRenamed: (nextSlug) => {
            queryClient.removeQueries({
              queryKey: ['notebook-by-url', userId, isAuthenticated, userName, notebookSlug],
            });
            const nextBase = `/n/${encodeURIComponent(userName)}/${encodeURIComponent(nextSlug)}`;
            const target = pageSlug ? `${nextBase}/${encodeURIComponent(pageSlug)}` : nextBase;
            void navigate(target, { replace: true });
          },
          visibilityPending: visibilityMutation.isPending,
          onConfirmPublishNotebook: () => {
            setActiveDialog(null);
            visibilityMutation.mutate('public');
          },
          trashNotebookPending: trashNotebookMutation.isPending,
          onConfirmTrashNotebook: () => trashNotebookMutation.mutate(),
          trashPagePending: pageMutations.trashMutation.isPending,
          onConfirmTrashPage: (id) => pageMutations.trashMutation.mutate(id),
          onTrashRestored: () => {
            if (notebookId) {
              void queryClient.invalidateQueries({ queryKey: ['pages', notebookId, 'tree'] });
              void queryClient.invalidateQueries({ queryKey: ['notes-search', notebookId] });
            }
            invalidateNotebooks();
          },
        }}
      />
    </div>
  );
}
