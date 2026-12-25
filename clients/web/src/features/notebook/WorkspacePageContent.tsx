import { lazy, Suspense, type RefObject } from 'react';
import { Link } from 'react-router';
import { describeProblem } from '@core/http/api-problem';
import { useTranslator } from '@core/i18n/translator';
import type { PageDetail, PageTreeNode } from '@core/pages/page-api';
import type { OutlineItem } from './editor/block-adapter';
import type { EditorHeaderState } from './editor/EditorHeaderActions';
import type { PageEditorHandle } from './editor/PageEditor';

const LazyPageEditor = lazy(() =>
  import('./editor/PageEditor').then((module) => ({ default: module.PageEditor })),
);

interface WorkspacePageContentProps {
  baseUrl: string;
  pageSlug: string | null;
  pageId: string | null;
  activePage: PageDetail | null;
  activeTreeNode: PageTreeNode | null;
  prevPage: PageTreeNode | null;
  nextPage: PageTreeNode | null;
  fullWidth: boolean;
  canWrite: boolean;
  accessCode: string | null;
  codeEpoch: number;
  isEditing: boolean;
  actionError: unknown;
  pagePending: boolean;
  pageHasError: boolean;
  pageNotFound: boolean;
  pageError: unknown;
  treeError: unknown;
  treeHasError: boolean;
  locationRevealBlockId: string | null;
  editorRef: RefObject<PageEditorHandle | null>;
  onRetryPage: () => void;
  onHeaderStateChange: (state: EditorHeaderState | null) => void;
  onRevealHandled: () => void;
  onPageUpdated: () => void;
  onOutlineChange: (items: OutlineItem[]) => void;
  onDirtyChange: (dirty: boolean) => void;
}

export function WorkspacePageContent({
  baseUrl,
  pageSlug,
  pageId,
  activePage,
  activeTreeNode,
  prevPage,
  nextPage,
  fullWidth,
  canWrite,
  accessCode,
  codeEpoch,
  isEditing,
  actionError,
  pagePending,
  pageHasError,
  pageNotFound,
  pageError,
  treeError,
  treeHasError,
  locationRevealBlockId,
  editorRef,
  onRetryPage,
  onHeaderStateChange,
  onRevealHandled,
  onPageUpdated,
  onOutlineChange,
  onDirtyChange,
}: WorkspacePageContentProps) {
  const t = useTranslator();
  const actionFailure = actionError ? describeProblem(actionError, t) : null;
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
    <div className="relative flex min-h-0 flex-1 flex-col">
      {!fullWidth && activePage && !isEditing && prevPage && (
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

      {!fullWidth && activePage && !isEditing && nextPage && (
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
        ) : pagePending && !pageNotFound && (pageId !== null || !treeHasError) ? (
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
        ) : pageHasError || !activePage ? (
          <div className="flex flex-col items-center gap-3 py-12 text-center">
            <p
              className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
              role="alert"
            >
              {describeProblem(pageId ? pageError : treeError, t).message}
            </p>
            <button className="btn btn--tonal" type="button" onClick={onRetryPage}>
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
                onHeaderStateChange={onHeaderStateChange}
                initialRevealBlockId={locationRevealBlockId}
                onRevealHandled={onRevealHandled}
                onPageUpdated={onPageUpdated}
                onOutlineChange={onOutlineChange}
                onDirtyChange={onDirtyChange}
              />
            </Suspense>

            {!isEditing && Boolean(prevPage ?? nextPage) && (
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
                      <span className="text-[0.6875rem] text-muted">{t('pages.prevPage')}</span>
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
                      <span className="text-[0.6875rem] text-muted">{t('pages.nextPage')}</span>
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
  );
}
