import { useRef, useState } from 'react';
import { Link } from 'react-router';
import { useTranslator } from '@core/i18n/translator';
import type { NotebookRead } from '@core/notebooks/notebook-api';
import type { PageDetail, PageTreeNode } from '@core/pages/page-api';
import { handleMenuKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { CopyTitleButton } from './CopyTitleButton';
import {
  EditorFontSizeMenuItems,
  EditorHeaderActions,
  type EditorHeaderState,
} from './editor/EditorHeaderActions';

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
  editorHeaderState: EditorHeaderState | null;
  onRefreshPage: () => void;
  onOpenSearch: () => void;
  onOpenMobileSidebar: () => void;
  onToggleLeftSidebar: () => void;
  onToggleFullWidth: () => void;
  onOpenMobileRightPanel: () => void;
  onToggleRightPanel: () => void;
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
  editorHeaderState,
  onRefreshPage,
  onOpenSearch,
  onOpenMobileSidebar,
  onToggleLeftSidebar,
  onToggleFullWidth,
  onOpenMobileRightPanel,
  onToggleRightPanel,
}: WorkspaceHeaderProps) {
  const t = useTranslator();
  const [desktopEditorMenuOpen, setDesktopEditorMenuOpen] = useState(false);
  const [mobileMenuOpen, setMobileMenuOpen] = useState(false);
  const mobileMenuRef = useRef<HTMLDivElement>(null);

  useDismissibleMenu(
    desktopEditorMenuOpen,
    () => setDesktopEditorMenuOpen(false),
    '[data-page-editor-menu]',
  );
  useDismissibleMenu(mobileMenuOpen, () => setMobileMenuOpen(false), '[data-mobile-header-menu]');

  const pageTitle = activePage ? activePage.title : notebook.title;

  return (
    <header className="relative z-20 grid h-12 shrink-0 grid-cols-[auto_minmax(0,1fr)_auto] items-center gap-2 border-b border-ink/8 px-3 sm:px-4 md:grid-cols-[1fr_auto_1fr]">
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
            className="hidden min-w-0 items-center gap-1.5 overflow-hidden text-xs text-muted md:flex"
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

      <div className="flex max-w-full min-w-0 items-center justify-center overflow-hidden">
        <h1 className="flex max-w-full min-w-0 text-sm font-medium text-ink">
          <CopyTitleButton
            title={pageTitle}
            icon={activePage?.icon}
            className="flex max-w-full min-w-0 cursor-pointer items-center gap-2 rounded-lg px-2 py-1 transition-colors hover:bg-ink/5"
          />
        </h1>
      </div>

      <div className="flex shrink-0 items-center justify-end gap-1">
        <div className="hidden items-center gap-1 md:flex">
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
          {editorHeaderState && (
            <EditorHeaderActions
              {...editorHeaderState}
              menuOpen={desktopEditorMenuOpen}
              onToggleMenu={() => setDesktopEditorMenuOpen((open) => !open)}
              onOpenImport={(format) => {
                setDesktopEditorMenuOpen(false);
                editorHeaderState.onOpenImport(format);
              }}
              onExport={(format) => {
                setDesktopEditorMenuOpen(false);
                editorHeaderState.onExport(format);
              }}
            />
          )}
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
            className="btn btn--icon h-8 w-8"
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

        <div className="flex items-center gap-1 md:hidden">
          {editorHeaderState?.isEditing ? (
            <>
              <button
                type="button"
                className="btn btn--text h-8 px-2 text-xs"
                disabled={editorHeaderState.saving}
                onClick={editorHeaderState.onCancel}
              >
                {t('editor.cancel')}
              </button>
              <button
                type="button"
                className="btn btn--filled h-8 px-2.5 text-xs"
                disabled={editorHeaderState.saving}
                onClick={editorHeaderState.onSave}
              >
                {editorHeaderState.saving ? t('editor.saving') : t('editor.save')}
              </button>
            </>
          ) : (
            <div className="relative" data-mobile-header-menu>
              <button
                type="button"
                className="btn btn--icon h-8 w-8"
                aria-label={t('editor.moreActions')}
                aria-expanded={mobileMenuOpen}
                aria-haspopup="menu"
                onClick={() => setMobileMenuOpen((open) => !open)}
              >
                <svg className="h-4 w-4" viewBox="0 0 24 24" fill="currentColor" aria-hidden="true">
                  <circle cx="5" cy="12" r="1.8" />
                  <circle cx="12" cy="12" r="1.8" />
                  <circle cx="19" cy="12" r="1.8" />
                </svg>
              </button>

              {mobileMenuOpen && (
                <div
                  ref={mobileMenuRef}
                  role="menu"
                  onKeyDown={(event) =>
                    handleMenuKeyDown(event, mobileMenuRef, () => setMobileMenuOpen(false))
                  }
                  className="menu-pop absolute top-10 right-0 z-30 w-48 rounded-2xl border border-line-strong/35 bg-elevated p-1.5 shadow-xl backdrop-blur-md"
                >
                  <div
                    role="group"
                    className={editorHeaderState ? 'border-b border-line-strong/35 pb-1' : ''}
                  >
                    {editorHeaderState?.canEdit && (
                      <button
                        type="button"
                        role="menuitem"
                        onClick={() => {
                          setMobileMenuOpen(false);
                          editorHeaderState.onStartEditing();
                        }}
                        className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6"
                      >
                        {t('editor.edit')}
                      </button>
                    )}
                    <button
                      type="button"
                      role="menuitem"
                      onClick={() => {
                        setMobileMenuOpen(false);
                        onOpenSearch();
                      }}
                      className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6"
                    >
                      {t('search.title')}
                    </button>
                    {activePage && (
                      <button
                        type="button"
                        role="menuitem"
                        disabled={pageRefreshing}
                        onClick={() => {
                          setMobileMenuOpen(false);
                          onRefreshPage();
                        }}
                        className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6 disabled:opacity-50"
                      >
                        {t('pages.refreshPage')}
                      </button>
                    )}
                  </div>

                  {editorHeaderState && (
                    <div
                      role="group"
                      aria-label={t('editor.fontSize')}
                      className="border-b border-line-strong/35 py-1"
                    >
                      <EditorFontSizeMenuItems />
                    </div>
                  )}

                  {editorHeaderState &&
                    (['native', 'markdown'] as const).map((format) => (
                      <div
                        key={format}
                        role="group"
                        className="border-b border-line-strong/35 pt-1 first:pt-0 last:border-0"
                      >
                        {editorHeaderState.canEdit && (
                          <button
                            type="button"
                            role="menuitem"
                            disabled={editorHeaderState.exporting}
                            onClick={() => {
                              setMobileMenuOpen(false);
                              editorHeaderState.onOpenImport(format);
                            }}
                            className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6 disabled:opacity-50"
                          >
                            {t(
                              format === 'native' ? 'editor.importNative' : 'editor.importMarkdown',
                            )}
                          </button>
                        )}
                        <button
                          type="button"
                          role="menuitem"
                          disabled={editorHeaderState.exporting}
                          onClick={() => {
                            setMobileMenuOpen(false);
                            editorHeaderState.onExport(format);
                          }}
                          className="flex w-full cursor-pointer items-center rounded-xl px-2.5 py-2 text-left text-xs text-ink hover:bg-ink/6 disabled:opacity-50"
                        >
                          {t(format === 'native' ? 'editor.exportNative' : 'editor.exportMarkdown')}
                        </button>
                      </div>
                    ))}
                </div>
              )}
            </div>
          )}

          <button
            type="button"
            className="btn btn--icon h-8 w-8"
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
        </div>
      </div>
    </header>
  );
}
