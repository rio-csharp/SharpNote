import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { formatRelativeDate } from '@core/i18n/format-date';
import { useI18nStore, useTranslator, type MessageKey } from '@core/i18n/translator';
import {
  notebookApi,
  type NotebookScope,
  type NotebookSummary,
} from '@core/notebooks/notebook-api';
import {
  NotebookFormModal,
  type NotebookFormValues,
} from '@core/notebooks/NotebookFormModal';
import { NotebookPanel, type PanelMode } from '@core/notebooks/NotebookPanel';
import { SearchModal } from '@core/search/SearchModal';
import type { SearchNoteHit } from '@core/search/search-api';
import { ConfirmModal } from '@core/ui/ConfirmModal';
import { PlusIcon, RefreshIcon, SearchIcon } from '@core/ui/icons';
import { handleRovingKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { DeleteNotebookDialog } from './DeleteNotebookDialog';
import { HomeEmptyState } from './HomeEmptyState';
import { HomeSearchBar } from './HomeSearchBar';
import { NotebookCard } from './NotebookCard';
import { NotebookListSkeleton } from './NotebookListSkeleton';
import { useHomeNotebooks } from './use-home-notebooks';

interface Tab {
  scope: NotebookScope;
  label: MessageKey;
  needsAccount: boolean;
}

const TABS: readonly Tab[] = [
  { scope: 'mine', label: 'notebooks.tabMine', needsAccount: true },
  { scope: 'shared', label: 'notebooks.tabShared', needsAccount: true },
  { scope: 'public', label: 'notebooks.tabPublic', needsAccount: false },
  { scope: 'trash', label: 'notebooks.tabTrash', needsAccount: true },
];

export function Home() {
  const { sessionId, isAuthenticated } = useAuth();
  const workspaceKey = sessionId ?? (isAuthenticated ? 'auth' : 'guest');
  return <HomeWorkspace key={workspaceKey} />;
}

function HomeWorkspace() {
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const navigate = useNavigate();

  const searchInputRef = useRef<HTMLInputElement>(null);
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);

  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [publishingNotebook, setPublishingNotebook] = useState<NotebookSummary | null>(null);
  const [deletingNotebook, setDeletingNotebook] = useState<NotebookSummary | null>(null);
  const [menuId, setMenuId] = useState<string | null>(null);
  const [searchModalOpen, setSearchModalOpen] = useState(false);
  const [panel, setPanel] = useState<{ notebook: NotebookSummary; mode: PanelMode } | null>(null);
  const [formState, setFormState] = useState<
    { mode: 'create' } | { mode: 'edit'; notebook: NotebookSummary } | null
  >(null);

  const notebooks = useHomeNotebooks({
    searchInputRef,
    onResetTransientUi: () => {
      setConfirmingId(null);
      setMenuId(null);
      setPanel(null);
    },
    onDeleted: () => setDeletingNotebook(null),
  });

  const { signedIn } = notebooks;
  const effectiveFormState = signedIn ? formState : null;
  const effectivePanel = signedIn ? panel : null;

  useDismissibleMenu(menuId !== null, () => setMenuId(null), '[data-card-menu]');

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (
        effectiveFormState !== null ||
        effectivePanel !== null ||
        deletingNotebook !== null ||
        publishingNotebook !== null ||
        searchModalOpen
      ) {
        return;
      }

      const active = document.activeElement;
      const typing =
        active instanceof HTMLInputElement ||
        active instanceof HTMLTextAreaElement ||
        (active instanceof HTMLElement && active.isContentEditable);
      const slashShortcut =
        event.key === '/' && !event.ctrlKey && !event.metaKey && !event.altKey;
      const searchPaletteShortcut =
        signedIn &&
        (event.metaKey || event.ctrlKey) &&
        !event.altKey &&
        event.key.toLowerCase() === 'k';

      if (searchPaletteShortcut) {
        event.preventDefault();
        setSearchModalOpen(true);
        return;
      }

      if (typing || !slashShortcut) {
        return;
      }

      event.preventDefault();
      searchInputRef.current?.focus();
    };

    document.addEventListener('keydown', onKeyDown);
    return () => document.removeEventListener('keydown', onKeyDown);
  }, [
    effectiveFormState,
    effectivePanel,
    deletingNotebook,
    publishingNotebook,
    searchModalOpen,
    signedIn,
  ]);

  const loadFailure = notebooks.loadError ? describeProblem(notebooks.loadError, t) : null;
  const actionFailure = notebooks.actionError ? describeProblem(notebooks.actionError, t) : null;

  function openCreate(): void {
    setPanel(null);
    notebooks.saveMutation.reset();
    setFormState({ mode: 'create' });
  }

  function openEdit(notebook: NotebookSummary): void {
    setMenuId(null);
    setPanel(null);
    notebooks.saveMutation.reset();
    setFormState({ mode: 'edit', notebook });
  }

  function closeForm(): void {
    notebooks.saveMutation.reset();
    setFormState(null);
  }

  function openPanel(notebook: NotebookSummary, mode: PanelMode): void {
    setMenuId(null);
    closeForm();
    setPanel({ notebook, mode });
  }

  function handleSubmitForm(values: NotebookFormValues): void {
    if (!effectiveFormState || notebooks.saveMutation.isPending) {
      return;
    }

    const creating = effectiveFormState.mode === 'create';
    notebooks.saveMutation.mutate(
      {
        creating,
        id: creating ? null : effectiveFormState.notebook.id,
        title: values.title,
        description: values.description,
        icon: values.icon,
        slug: values.slug,
      },
      {
        onSuccess: (saved) => {
          closeForm();
          if (creating && saved) {
            notebooks.resetSearchInput();
            void navigate(
              `/n/${encodeURIComponent(saved.ownerUserName)}/${encodeURIComponent(saved.slug)}`,
            );
          }
        },
      },
    );
  }

  function runCardAction(id: string, run: () => Promise<unknown>, evict?: NotebookSummary): void {
    setMenuId(null);
    setConfirmingId(null);
    notebooks.runAction(id, run, evict);
  }

  function handleSelectSearchHit(hit: SearchNoteHit): void {
    setSearchModalOpen(false);
    const url = `/n/${encodeURIComponent(hit.ownerUserName)}/${encodeURIComponent(hit.notebookSlug)}/${encodeURIComponent(hit.pageSlug)}`;
    void navigate(url, hit.blockId ? { state: { revealBlockId: hit.blockId } } : undefined);
  }

  return (
    <div className="flex flex-1 flex-col">
      <section className="mx-auto flex w-full max-w-5xl flex-1 flex-col px-4 pt-4 pb-16 sm:pt-6">
        <div className="mx-auto w-full max-w-xl text-center">
          {signedIn ? (
            <h1 className="sr-only">SharpNote</h1>
          ) : (
            <h1 className="bg-linear-to-r from-brand-1 via-brand-2 to-brand-3 bg-clip-text pt-2 pb-1 text-3xl font-bold tracking-tight text-transparent sm:pt-4 sm:text-4xl">
              SharpNote
            </h1>
          )}

          <HomeSearchBar
            signedIn={signedIn}
            queryInput={notebooks.queryInput}
            inputRef={searchInputRef}
            onChange={notebooks.handleSearchInput}
            onClear={notebooks.clearSearch}
            onSubmit={notebooks.handleSearchSubmit}
          />
        </div>

        <div className="mt-8 flex flex-wrap items-center gap-3">
          {signedIn && (
            <div
              className="flex max-w-full items-center gap-3.5 overflow-x-auto border-b border-ink/10 sm:gap-5"
              role="tablist"
              aria-label={t('notebooks.tabs')}
            >
              {TABS.map((tab, index) => {
                const selected = notebooks.effectiveScope === tab.scope;
                return (
                  <button
                    key={tab.scope}
                    ref={(el) => {
                      tabRefs.current[index] = el;
                    }}
                    id={`home-tab-${tab.scope}`}
                    className="relative flex-none cursor-pointer pb-2.5 text-[0.8125rem] font-medium whitespace-nowrap transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary after:absolute after:inset-x-0 after:bottom-0 after:h-0.5 after:rounded-full after:bg-primary after:transition-opacity aria-selected:text-ink aria-selected:after:opacity-100 aria-[selected=false]:text-muted aria-[selected=false]:hover:text-ink aria-[selected=false]:after:opacity-0"
                    type="button"
                    role="tab"
                    aria-selected={selected}
                    aria-controls="home-notebooks-panel"
                    tabIndex={selected ? 0 : -1}
                    onClick={() => notebooks.selectScope(tab.scope)}
                    onKeyDown={(event) =>
                      handleRovingKeyDown(event, TABS.length, index, (next) => {
                        const nextTab = TABS[next];
                        if (nextTab) {
                          notebooks.selectScope(nextTab.scope);
                          tabRefs.current[next]?.focus();
                        }
                      })
                    }
                  >
                    {t(tab.label)}
                  </button>
                );
              })}
            </div>
          )}

          <div className="ml-auto flex items-center gap-2">
            {signedIn ? (
              <>
                <button
                  type="button"
                  className="btn btn--text text-muted hover:text-ink"
                  aria-label={t('home.globalSearch')}
                  title={t('home.globalSearch')}
                  onClick={() => setSearchModalOpen(true)}
                >
                  <SearchIcon className="h-4 w-4" strokeWidth={2} />
                  <span className="hidden sm:inline">{t('home.globalSearch')}</span>
                </button>
                <button
                  type="button"
                  className="btn btn--icon"
                  aria-label={t('notebooks.refresh')}
                  title={t('notebooks.refresh')}
                  disabled={notebooks.isRefreshing}
                  onClick={() => void notebooks.handleRefresh()}
                >
                  <RefreshIcon className={`h-4 w-4 ${notebooks.isRefreshing ? 'animate-spin' : ''}`} />
                </button>
                <button className="btn btn--tonal" type="button" onClick={openCreate}>
                  <PlusIcon className="h-4 w-4" />
                  {t('notebooks.new')}
                </button>
              </>
            ) : (
              <>
                <p className="text-sm text-muted">{t('notebooks.signInHint')}</p>
                <button
                  type="button"
                  className="btn btn--icon"
                  aria-label={t('notebooks.refresh')}
                  title={t('notebooks.refresh')}
                  disabled={notebooks.isRefreshing}
                  onClick={() => void notebooks.handleRefresh()}
                >
                  <RefreshIcon className={`h-4 w-4 ${notebooks.isRefreshing ? 'animate-spin' : ''}`} />
                </button>
              </>
            )}
          </div>
        </div>

        {effectiveFormState && (
          <NotebookFormModal
            key={
              effectiveFormState.mode === 'create'
                ? 'create'
                : `edit-${effectiveFormState.notebook.id}`
            }
            mode={effectiveFormState.mode}
            initialTitle={
              effectiveFormState.mode === 'edit' ? effectiveFormState.notebook.title : ''
            }
            initialDescription={
              effectiveFormState.mode === 'edit'
                ? (effectiveFormState.notebook.description ?? '')
                : ''
            }
            initialIcon={
              effectiveFormState.mode === 'edit' ? (effectiveFormState.notebook.icon ?? '') : ''
            }
            pending={notebooks.saveMutation.isPending}
            error={notebooks.saveMutation.error}
            onSubmit={handleSubmitForm}
            onReload={() => {
              void notebooks.invalidateNotebooks();
              closeForm();
            }}
            onClose={closeForm}
          />
        )}

        {effectivePanel && (
          <NotebookPanel
            key={`${effectivePanel.notebook.id}-${effectivePanel.mode}`}
            notebook={effectivePanel.notebook}
            mode={effectivePanel.mode}
            onClose={() => setPanel(null)}
            onChanged={() => void notebooks.invalidateNotebooks()}
          />
        )}

        {publishingNotebook && (
          <ConfirmModal
            title={t('notebooks.publishTitle')}
            subtitle={publishingNotebook.title}
            body={<p className="text-sm text-ink">{t('notebooks.confirmPublish')}</p>}
            cancelLabel={t('notebooks.cancel')}
            confirmLabel={t('notebooks.publishAction')}
            pending={notebooks.busyId === publishingNotebook.id}
            onCancel={() => setPublishingNotebook(null)}
            onConfirm={() => {
              const target = publishingNotebook;
              setPublishingNotebook(null);
              runCardAction(target.id, () => notebookApi.changeVisibility(target.id, 'public'));
            }}
          />
        )}

        {deletingNotebook && (
          <DeleteNotebookDialog
            title={deletingNotebook.title}
            pending={notebooks.deleteMutation.isPending}
            error={notebooks.deleteMutation.error}
            onClose={() => {
              notebooks.deleteMutation.reset();
              setDeletingNotebook(null);
            }}
            onConfirm={() => notebooks.deleteMutation.mutate(deletingNotebook)}
          />
        )}

        {searchModalOpen && (
          <SearchModal
            canSearchAll={signedIn}
            onSelectHit={handleSelectSearchHit}
            onClose={() => setSearchModalOpen(false)}
          />
        )}

        <div
          id="home-notebooks-panel"
          role={signedIn ? 'tabpanel' : undefined}
          aria-labelledby={signedIn ? `home-tab-${notebooks.effectiveScope}` : undefined}
        >
          {actionFailure && (
            <p
              className="mt-4 rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
              role="alert"
            >
              {actionFailure.message}
            </p>
          )}

          <div className="mt-4 flex-1" aria-busy={notebooks.loading}>
            {loadFailure ? (
              <div className="flex flex-col items-center gap-3 py-12 text-center">
                <p
                  className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
                  role="alert"
                >
                  {loadFailure.message}
                </p>
                <button className="btn btn--tonal" type="button" onClick={notebooks.refetch}>
                  {t('notebooks.retry')}
                </button>
              </div>
            ) : notebooks.result === null ? (
              <NotebookListSkeleton />
            ) : notebooks.items.length === 0 ? (
              <HomeEmptyState
                scope={notebooks.effectiveScope}
                appliedQuery={notebooks.appliedQuery}
                signedIn={signedIn}
                onClearSearch={notebooks.clearSearch}
                onCreateNotebook={openCreate}
              />
            ) : (
              <>
                <ul
                  className={`grid grid-cols-1 gap-2.5 transition-opacity sm:grid-cols-2 sm:gap-4 lg:grid-cols-3 ${notebooks.loading ? 'opacity-60' : ''}`}
                >
                  {notebooks.items.map((notebook) => (
                    <NotebookCard
                      key={notebook.id}
                      notebook={notebook}
                      effectiveScope={notebooks.effectiveScope}
                      menuOpen={menuId === notebook.id}
                      confirming={confirmingId === notebook.id}
                      busy={notebooks.busyId !== null || notebooks.isPlaceholderData}
                      formattedDate={formatRelativeDate(
                        notebooks.effectiveScope === 'trash'
                          ? (notebook.trashedAtUtc ?? notebook.lastActivityAtUtc)
                          : notebook.lastActivityAtUtc,
                        locale,
                        notebooks.nowMs,
                      )}
                      onToggleMenu={() =>
                        setMenuId((current) => (current === notebook.id ? null : notebook.id))
                      }
                      onCloseMenu={() => setMenuId(null)}
                      onEdit={() => openEdit(notebook)}
                      onOpenPanel={(mode) => openPanel(notebook, mode)}
                      onRequestPublish={() => {
                        setMenuId(null);
                        setPublishingNotebook(notebook);
                      }}
                      onRequestDelete={() => {
                        setMenuId(null);
                        notebooks.deleteMutation.reset();
                        setDeletingNotebook(notebook);
                      }}
                      onRunAction={(run, evictCaches) =>
                        runCardAction(notebook.id, run, evictCaches ? notebook : undefined)
                      }
                      onRequestConfirmation={() => {
                        setMenuId(null);
                        setConfirmingId(notebook.id);
                      }}
                      onCancelConfirm={() => setConfirmingId(null)}
                    />
                  ))}
                </ul>

                {notebooks.totalPages > 1 && (
                  <nav className="mt-6 flex items-center justify-center gap-3">
                    <button
                      className="btn btn--tonal"
                      type="button"
                      disabled={notebooks.page <= 1 || notebooks.loading}
                      onClick={() => notebooks.goToPage(notebooks.page - 1)}
                    >
                      {t('notebooks.prev')}
                    </button>
                    <span className="text-sm text-muted">
                      {t('notebooks.pageOf', { page: notebooks.page, total: notebooks.totalPages })}
                    </span>
                    <button
                      className="btn btn--tonal"
                      type="button"
                      disabled={notebooks.page >= notebooks.totalPages || notebooks.loading}
                      onClick={() => notebooks.goToPage(notebooks.page + 1)}
                    >
                      {t('notebooks.next')}
                    </button>
                  </nav>
                )}
              </>
            )}
          </div>
        </div>
      </section>
    </div>
  );
}
