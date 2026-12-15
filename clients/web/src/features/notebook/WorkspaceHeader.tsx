import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';
import type { NotebookRead } from '@core/notebooks/notebook-api';
import type { PageDetail, PageTreeNode } from '@core/pages/page-api';

export interface WorkspaceHeaderProps {
  notebook: NotebookRead;
  baseUrl: string;
  activePage: PageDetail | null;
  breadcrumbs: readonly PageTreeNode[];
  leftOpen: boolean;
  rightOpen: boolean;
  mobileRightOpen: boolean;
  fullWidth: boolean;
  pageRefreshing: boolean;
  onRefreshPage: () => void;
  onOpenSearch: () => void;
  onOpenMobileSidebar: () => void;
  onToggleLeftSidebar: () => void;
  onToggleFullWidth: () => void;
  onOpenMobileRightPanel: () => void;
  onToggleRightPanel: () => void;
  onHeaderActionsSlot: (el: HTMLDivElement | null) => void;
}

export function WorkspaceHeader({
  notebook,
  baseUrl,
  activePage,
  breadcrumbs,
  leftOpen,
  rightOpen,
  mobileRightOpen,
  fullWidth,
  pageRefreshing,
  onRefreshPage,
  onOpenSearch,
  onOpenMobileSidebar,
  onToggleLeftSidebar,
  onToggleFullWidth,
  onOpenMobileRightPanel,
  onToggleRightPanel,
  onHeaderActionsSlot,
}: WorkspaceHeaderProps) {
  const t = useTranslator();

  return (
    <header className="relative z-20 grid h-12 shrink-0 grid-cols-[1fr_auto_1fr] items-center gap-2 border-b border-ink/8 px-3 sm:px-4">
      <div className="flex min-w-0 items-center justify-start gap-1.5 overflow-hidden">
        <button
          type="button"
          className="btn btn--icon h-8 w-8 shrink-0 lg:hidden"
          aria-label={t('pages.openSidebar')}
          onClick={onOpenMobileSidebar}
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
          onClick={onToggleLeftSidebar}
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
            aria-label={t('pages.breadcrumb')}
            className="hidden min-w-0 items-center gap-1.5 overflow-hidden text-xs text-muted sm:flex"
          >
            <Link to={baseUrl} className="max-w-36 truncate transition-colors hover:text-ink">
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

      <div className="flex max-w-full min-w-0 items-center justify-center gap-2 overflow-hidden">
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
        <button
          type="button"
          className="btn btn--icon h-8 w-8"
          aria-label={t('search.open')}
          title={t('search.open')}
          onClick={onOpenSearch}
        >
          <svg
            className="h-4.5 w-4.5"
            viewBox="0 0 24 24"
            fill="none"
            stroke="currentColor"
            strokeWidth={1.8}
            strokeLinecap="round"
            aria-hidden="true"
          >
            <circle cx="11" cy="11" r="7" />
            <path d="m20 20-3.6-3.6" />
          </svg>
        </button>
        {activePage && (
          <button
            type="button"
            className="btn btn--icon h-8 w-8"
            aria-label={t('pages.refreshPage')}
            title={t('pages.refreshPage')}
            disabled={pageRefreshing}
            onClick={onRefreshPage}
          >
            <svg
              className={`h-4.5 w-4.5 ${pageRefreshing ? 'animate-spin' : ''}`}
              viewBox="0 0 24 24"
              fill="none"
              stroke="currentColor"
              strokeWidth={1.8}
              strokeLinecap="round"
              strokeLinejoin="round"
              aria-hidden="true"
            >
              <path d="M20 11a8 8 0 0 0-14.6-4.6L4 8M4 4v4h4M4 13a8 8 0 0 0 14.6 4.6L20 16m0 4v-4h-4" />
            </svg>
          </button>
        )}
        <div ref={onHeaderActionsSlot} className="flex items-center gap-1" />
        <button
          type="button"
          className="btn btn--icon h-8 w-8"
          aria-label={fullWidth ? t('pages.widthContainer') : t('pages.widthFull')}
          aria-pressed={fullWidth}
          title={fullWidth ? t('pages.widthContainer') : t('pages.widthFull')}
          onClick={onToggleFullWidth}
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
          onClick={onOpenMobileRightPanel}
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
          onClick={onToggleRightPanel}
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
  );
}
