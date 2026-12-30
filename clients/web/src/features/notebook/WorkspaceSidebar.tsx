import { useRef } from 'react';
import { Link } from 'react-router';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import type { NotebookRead } from '@core/notebooks/notebook-api';
import type { PanelMode } from '@core/notebooks/NotebookPanel';
import type { PageTreeNode } from '@core/pages/page-api';
import { HeaderControls } from '@core/ui/HeaderControls';
import {
  ChevronLeftIcon,
  CloseIcon,
  MoreHorizontalIcon,
  PlusIcon,
  RefreshIcon,
  SearchIcon,
} from '@core/ui/icons';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { CopyTitleButton } from './CopyTitleButton';
import { usePageTreeActions } from './page-tree-context';
import { PageTree } from './PageTree';

export interface WorkspaceSidebarProps {
  notebook: NotebookRead;
  canManage: boolean;
  isOwner: boolean;
  search: string;
  isSearching: boolean;
  notebookMenuOpen: boolean;
  treePending: boolean;
  treeError: unknown;
  treeRefreshing: boolean;
  tree: readonly PageTreeNode[];
  visibleTree: readonly PageTreeNode[];
  activePageId: string | null;
  expandedIds: ReadonlySet<string>;
  onCloseMobileSidebar: () => void;
  onToggleNotebookMenu: () => void;
  onCloseNotebookMenu: () => void;
  onStartCreateRoot: () => void;
  onOpenTrash: () => void;
  onOpenNotebookEdit: () => void;
  onOpenNotebookPanel: (mode: PanelMode) => void;
  onToggleVisibility: () => void;
  onConfirmTrashNotebook: () => void;
  onSearchChange: (value: string) => void;
  onForgetCode: () => void;
  onRefreshTree: () => void;
}

export function WorkspaceSidebar({
  notebook,
  canManage,
  isOwner,
  search,
  isSearching,
  notebookMenuOpen,
  treePending,
  treeError,
  treeRefreshing,
  tree,
  visibleTree,
  activePageId,
  expandedIds,
  onCloseMobileSidebar,
  onToggleNotebookMenu,
  onCloseNotebookMenu,
  onStartCreateRoot,
  onOpenTrash,
  onOpenNotebookEdit,
  onOpenNotebookPanel,
  onToggleVisibility,
  onConfirmTrashNotebook,
  onSearchChange,
  onForgetCode,
  onRefreshTree,
}: WorkspaceSidebarProps) {
  const t = useTranslator();
  const { canWrite, busy, inlineCreateParentId } = usePageTreeActions();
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
          <ChevronLeftIcon className="h-4 w-4" strokeWidth={2} />
        </Link>

        <CopyTitleButton
          title={notebook.title}
          icon={notebook.icon}
          iconClassName="shrink-0 text-base leading-none"
          className="group flex min-w-0 flex-1 cursor-pointer items-center gap-1.5 rounded-lg px-1 py-1 text-left text-sm font-semibold tracking-tight text-ink transition-colors hover:bg-ink/5 hover:text-primary"
        />

        <button
          type="button"
          className="btn btn--icon h-8 w-8 shrink-0"
          aria-label={t('pages.refreshTree')}
          title={t('pages.refreshTree')}
          disabled={treeRefreshing}
          onClick={onRefreshTree}
        >
          <RefreshIcon className={`h-4 w-4 ${treeRefreshing ? 'animate-spin' : ''}`} />
        </button>

        <div data-notebook-menu className="relative shrink-0">
          <button
            type="button"
            className="btn btn--icon h-8 w-8"
            aria-haspopup="menu"
            aria-expanded={notebookMenuOpen}
            aria-label={t('pages.notebookMenu')}
            disabled={busy}
            onClick={onToggleNotebookMenu}
          >
            <MoreHorizontalIcon className="h-4.5 w-4.5" />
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
          <CloseIcon className="h-4 w-4" />
        </button>
      </div>

      <div className="flex flex-col gap-2 border-b border-ink/8 px-2.5 py-2.5">
        <div className="flex items-center gap-1.5">
          <search className="flex min-w-0 flex-1">
            <label className="flex min-w-0 flex-1 items-center gap-1.5 rounded-xl border border-line-strong/40 bg-ink/3 px-2.5 py-1.5 text-xs transition-colors focus-within:border-primary focus-within:bg-card">
              <SearchIcon className="h-3.5 w-3.5 shrink-0 text-muted" strokeWidth={2} />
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
                  <CloseIcon className="h-3 w-3" strokeWidth={2.2} />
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
              disabled={busy}
              onClick={onStartCreateRoot}
            >
              <PlusIcon className="h-4 w-4" />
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
            activePageId={activePageId}
            expandedIds={expandedIds}
            allowDrag={!isSearching}
            highlightQuery={search}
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
