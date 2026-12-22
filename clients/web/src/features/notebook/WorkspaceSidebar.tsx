import { useRef } from 'react';
import { Link } from 'react-router';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import type { NotebookRead } from '@core/notebooks/notebook-api';
import type { PanelMode } from '@core/notebooks/NotebookPanel';
import type { MovePageRequest, PageTreeNode } from '@core/pages/page-api';
import { HeaderControls } from '@core/ui/HeaderControls';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { PageTree } from './PageTree';

export interface WorkspaceSidebarProps {
  notebook: NotebookRead;
  userName: string;
  notebookSlug: string;
  baseUrl: string;
  canWrite: boolean;
  canManage: boolean;
  isOwner: boolean;
  search: string;
  isSearching: boolean;
  notebookMenuOpen: boolean;
  mutationPending: boolean;
  movePending: boolean;
  treePending: boolean;
  treeError: unknown;
  tree: readonly PageTreeNode[];
  visibleTree: readonly PageTreeNode[];
  activePageId: string | null;
  expandedIds: ReadonlySet<string>;
  inlineCreateParentId: string | null | undefined;
  inlineRenameId: string | null;
  onCloseMobileSidebar: () => void;
  onToggleNotebookMenu: () => void;
  onCloseNotebookMenu: () => void;
  onStartCreateRoot: () => void;
  onStartCreateChild: (node: PageTreeNode) => void;
  onCommitInlineCreate: (parentId: string | null, title: string, onError: () => void) => void;
  onCancelInlineCreate: () => void;
  onStartRename: (id: string) => void;
  onCommitRename: (id: string, title: string, onError: () => void) => void;
  onCancelRename: () => void;
  onCommitIcon: (id: string, icon: string | null) => void;
  onOpenMove: (node: PageTreeNode) => void;
  onOpenTrash: () => void;
  onOpenNotebookEdit: () => void;
  onOpenNotebookPanel: (mode: PanelMode) => void;
  onToggleVisibility: () => void;
  onConfirmTrashNotebook: () => void;
  onSearchChange: (value: string) => void;
  onForgetCode: () => void;
  onRefreshTree: () => void;
  treeRefreshing: boolean;
  onToggleExpand: (id: string) => void;
  onChangeSlug: (node: PageTreeNode) => void;
  onCopyLink: (node: PageTreeNode) => void;
  onTrashPage: (node: PageTreeNode) => void;
  onMovePage: (pageId: string, move: MovePageRequest) => void;
}

export function WorkspaceSidebar({
  notebook,
  userName,
  notebookSlug,
  baseUrl,
  canWrite,
  canManage,
  isOwner,
  search,
  isSearching,
  notebookMenuOpen,
  mutationPending,
  movePending,
  treePending,
  treeError,
  tree,
  visibleTree,
  activePageId,
  expandedIds,
  inlineCreateParentId,
  inlineRenameId,
  onCloseMobileSidebar,
  onToggleNotebookMenu,
  onCloseNotebookMenu,
  onStartCreateRoot,
  onStartCreateChild,
  onCommitInlineCreate,
  onCancelInlineCreate,
  onStartRename,
  onCommitRename,
  onCancelRename,
  onCommitIcon,
  onOpenMove,
  onOpenTrash,
  onOpenNotebookEdit,
  onOpenNotebookPanel,
  onToggleVisibility,
  onConfirmTrashNotebook,
  onSearchChange,
  onForgetCode,
  onRefreshTree,
  treeRefreshing,
  onToggleExpand,
  onChangeSlug,
  onCopyLink,
  onTrashPage,
  onMovePage,
}: WorkspaceSidebarProps) {
  const t = useTranslator();
  const notebookMenuListRef = useRef<HTMLDivElement>(null);
  const showTree = visibleTree.length > 0 || inlineCreateParentId === null;

  return (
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
          onClick={onCloseMobileSidebar}
          title={notebook.title}
          className="flex min-w-0 flex-1 items-center gap-1.5 text-sm font-semibold tracking-tight text-ink transition-colors hover:text-primary"
        >
          {notebook.icon && (
            <span className="shrink-0 text-base leading-none" aria-hidden="true">
              {notebook.icon}
            </span>
          )}
          <span className="truncate">{notebook.title}</span>
        </Link>

        <button
          type="button"
          className="btn btn--icon h-8 w-8 shrink-0"
          aria-label={t('pages.refreshTree')}
          title={t('pages.refreshTree')}
          disabled={treeRefreshing}
          onClick={onRefreshTree}
        >
          <svg
            className={`h-4 w-4 ${treeRefreshing ? 'animate-spin' : ''}`}
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth={2}
            strokeLinecap="round"
            strokeLinejoin="round"
            aria-hidden="true"
          >
            <path d="M20 11a8 8 0 0 0-14.6-4.6L4 8M4 4v4h4M4 13a8 8 0 0 0 14.6 4.6L20 16m0 4v-4h-4" />
          </svg>
        </button>

        <div data-notebook-menu className="relative shrink-0">
          <button
            type="button"
            className="btn btn--icon h-8 w-8"
            aria-haspopup="menu"
            aria-expanded={notebookMenuOpen}
            aria-label={t('pages.notebookMenu')}
            disabled={mutationPending}
            onClick={onToggleNotebookMenu}
          >
            <svg className="h-4.5 w-4.5" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
              <circle cx="5" cy="12" r="1.7" />
              <circle cx="12" cy="12" r="1.7" />
              <circle cx="19" cy="12" r="1.7" />
            </svg>
          </button>

          {notebookMenuOpen && (
            <div
              ref={notebookMenuListRef}
              className="menu-pop absolute top-full right-0 z-30 mt-1 flex min-w-48 flex-col overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md"
              role="menu"
              onKeyDown={(event) => handleMenuKeyDown(event, notebookMenuListRef, onCloseNotebookMenu)}
            >
              {canWrite && (
                <>
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      onCloseNotebookMenu();
                      onStartCreateRoot();
                    }}
                  >
                    {t('pages.newPage')}
                  </button>
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      onCloseNotebookMenu();
                      onOpenTrash();
                    }}
                  >
                    {t('pages.trashList')}
                  </button>
                  <div className="my-1 border-t border-ink/8" role="separator" />
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={onOpenNotebookEdit}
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
                      onCloseNotebookMenu();
                      onOpenNotebookPanel('slug');
                    }}
                  >
                    {t('notebooks.changeSlug')}
                  </button>
                  <button
                    className="btn btn--text w-full justify-start"
                    type="button"
                    role="menuitem"
                    onClick={() => {
                      onCloseNotebookMenu();
                      onOpenNotebookPanel('share');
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
                        onCloseNotebookMenu();
                        onOpenNotebookPanel('code');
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
                      onCloseNotebookMenu();
                      onToggleVisibility();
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
                    onCloseNotebookMenu();
                    onConfirmTrashNotebook();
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
          onClick={onCloseMobileSidebar}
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
          <search className="flex min-w-0 flex-1">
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
                onChange={(event) => onSearchChange(event.target.value)}
                placeholder={t('pages.searchPlaceholder')}
                aria-label={t('pages.searchPlaceholder')}
                className="min-w-0 flex-1 appearance-none bg-transparent text-xs text-ink outline-none placeholder:text-muted [&::-webkit-search-cancel-button]:appearance-none"
              />
              {search && (
                <button
                  type="button"
                  className="shrink-0 cursor-pointer rounded-full p-0.5 text-muted hover:text-ink"
                  aria-label={t('home.searchClear')}
                  onClick={() => onSearchChange('')}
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
          </search>

          {canWrite && (
            <button
              type="button"
              className="btn btn--icon h-7.5 w-7.5 shrink-0 rounded-xl border border-line-strong/40 bg-ink/3"
              aria-label={t('pages.newPage')}
              title={t('pages.newPage')}
              disabled={mutationPending}
              onClick={onStartCreateRoot}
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
              {notebook.accessKind === 'access-code'
                ? t('pages.accessViaCode')
                : t('pages.accessReadOnly')}
            </span>
            {notebook.accessKind === 'access-code' && (
              <button
                type="button"
                className="text-[0.6875rem] font-medium text-primary hover:underline"
                onClick={onForgetCode}
              >
                {t('pages.forgetCode')}
              </button>
            )}
          </div>
        )}
      </div>

      <div className="flex min-h-0 flex-1 flex-col overflow-y-auto px-2 py-2">
        {treePending && tree.length === 0 ? (
          <p className="px-2 py-4 text-xs text-muted">{t('notebooks.loading')}</p>
        ) : treeError ? (
          <div className="flex flex-col gap-2 px-2 py-3">
            <p className="text-xs text-error" role="alert">
              {describeProblem(treeError, t).message}
            </p>
            <button
              className="btn btn--tonal self-start text-xs"
              type="button"
              onClick={onRefreshTree}
            >
              {t('notebooks.retry')}
            </button>
          </div>
        ) : showTree ? (
          <PageTree
            nodes={visibleTree}
            fullTree={tree}
            userName={userName}
            notebookSlug={notebookSlug}
            activePageId={activePageId}
            expandedIds={expandedIds}
            canWrite={canWrite}
            allowDrag={!isSearching}
            movePending={movePending}
            highlightQuery={search}
            busy={mutationPending}
            inlineCreateParentId={inlineCreateParentId}
            inlineRenameId={inlineRenameId}
            onToggleExpand={onToggleExpand}
            onSelectPage={onCloseMobileSidebar}
            onStartCreateChild={onStartCreateChild}
            onCommitInlineCreate={onCommitInlineCreate}
            onCancelInlineCreate={onCancelInlineCreate}
            onStartRename={onStartRename}
            onCommitRename={onCommitRename}
            onCancelRename={onCancelRename}
            onCommitIcon={onCommitIcon}
            onOpenMove={onOpenMove}
            onChangeSlug={onChangeSlug}
            onCopyLink={onCopyLink}
            onTrash={onTrashPage}
            onMove={onMovePage}
          />
        ) : tree.length === 0 ? (
          <div className="px-2 py-6 text-center">
            <p className="text-sm text-muted">{t('pages.emptyTree')}</p>
            {canWrite && <p className="mt-1 text-xs text-muted">{t('pages.emptyTreeHint')}</p>}
          </div>
        ) : (
          <p className="px-2 py-6 text-center text-xs text-muted">{t('pages.searchEmpty')}</p>
        )}
      </div>

      <div className="shrink-0 border-t border-ink/8 px-2 py-2">
        <HeaderControls variant="sidebar" />
      </div>
    </div>
  );
}
