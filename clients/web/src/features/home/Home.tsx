import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { useI18nStore, useTranslator, type MessageKey } from '@core/i18n/translator';
import {
  notebookApi,
  type NotebookScope,
  type NotebookSummary,
  type NotebookVisibility,
} from '@core/notebooks/notebook-api';
import {
  MAX_DESCRIPTION,
  MAX_SLUG,
  MAX_TITLE,
  NotebookFormModal,
  SLUG_PATTERN,
} from '@core/notebooks/NotebookFormModal';
import { NotebookPanel } from '@core/notebooks/NotebookPanel';
import type { PanelMode } from '@core/notebooks/notebook-roles';
import { NotebookCard } from './NotebookCard';
import { NotebookInvitations } from './NotebookInvitations';

const PAGE_SIZE = 12;
const SEARCH_DELAY_MS = 300;
const SKELETON_COUNT = 6;
const SCOPE_STORAGE_KEY = 'sharpnote.homeScope';
const VALID_SCOPES: ReadonlySet<NotebookScope> = new Set(['public', 'shared', 'mine', 'trash']);

function readStoredScope(): NotebookScope {
  try {
    const value = localStorage.getItem(SCOPE_STORAGE_KEY) as NotebookScope | null;
    return value !== null && VALID_SCOPES.has(value) ? value : 'public';
  } catch {
    return 'public';
  }
}

function rememberScope(scope: NotebookScope): void {
  try {
    localStorage.setItem(SCOPE_STORAGE_KEY, scope);
  } catch {
    // Ignore storage errors in restricted contexts.
  }
}

interface Tab {
  scope: NotebookScope;
  label: MessageKey;
  needsAccount: boolean;
}

const TABS: readonly Tab[] = [
  { scope: 'public', label: 'notebooks.tabPublic', needsAccount: false },
  { scope: 'shared', label: 'notebooks.tabShared', needsAccount: true },
  { scope: 'mine', label: 'notebooks.tabMine', needsAccount: true },
  { scope: 'trash', label: 'notebooks.tabTrash', needsAccount: true },
];

const EMPTY_KEYS: Readonly<Record<NotebookScope, MessageKey>> = {
  public: 'notebooks.emptyPublic',
  shared: 'notebooks.emptyShared',
  mine: 'notebooks.emptyMine',
  trash: 'notebooks.emptyTrash',
};

function slugify(value: string): string {
  return value
    .toLowerCase()
    .replace(/[^a-z0-9]+/g, '-')
    .replace(/^-+|-+$/g, '')
    .slice(0, MAX_SLUG)
    .replace(/-+$/g, '');
}

function EmptyStateIcon({ scope, searching }: { scope: NotebookScope; searching: boolean }) {
  if (searching) {
    return (
      <svg
        className="h-5 w-5"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        strokeWidth={1.7}
        strokeLinecap="round"
        aria-hidden="true"
      >
        <circle cx="11" cy="11" r="7" />
        <path d="m20 20-3.6-3.6" />
      </svg>
    );
  }

  if (scope === 'public') {
    return (
      <svg
        className="h-5 w-5"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        strokeWidth={1.7}
        strokeLinecap="round"
        strokeLinejoin="round"
        aria-hidden="true"
      >
        <circle cx="12" cy="12" r="9" />
        <path d="M3.6 9h16.8M3.6 15h16.8M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18" />
      </svg>
    );
  }

  if (scope === 'shared') {
    return (
      <svg
        className="h-5 w-5"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        strokeWidth={1.7}
        strokeLinecap="round"
        strokeLinejoin="round"
        aria-hidden="true"
      >
        <path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2" />
        <circle cx="9" cy="7" r="4" />
        <path d="M22 21v-2a4 4 0 0 0-3-3.87M16 3.13a4 4 0 0 1 0 7.75" />
      </svg>
    );
  }

  if (scope === 'trash') {
    return (
      <svg
        className="h-5 w-5"
        viewBox="0 0 24 24"
        fill="none"
        stroke="currentColor"
        strokeWidth={1.7}
        strokeLinecap="round"
        strokeLinejoin="round"
        aria-hidden="true"
      >
        <path d="M3 6h18M8 6V4h8v2M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6" />
      </svg>
    );
  }

  return (
    <svg
      className="h-5 w-5"
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.7}
      strokeLinecap="round"
      strokeLinejoin="round"
      aria-hidden="true"
    >
      <path d="M4 5.5A2.5 2.5 0 0 1 6.5 3H20v16H6.5A2.5 2.5 0 0 0 4 21.5v-16Z" />
      <path d="M4 21.5A2.5 2.5 0 0 1 6.5 19H20v2H6.5" />
    </svg>
  );
}

export function Home() {
  const { sessionId, isAuthenticated } = useAuth();
  const workspaceKey = sessionId ?? (isAuthenticated ? 'auth' : 'guest');
  return <HomeWorkspace key={workspaceKey} />;
}

function HomeWorkspace() {
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const { isAuthenticated: signedIn, user } = useAuth();
  const queryClient = useQueryClient();

  const searchInputRef = useRef<HTMLInputElement>(null);
  const searchTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const slugTouchedRef = useRef(false);

  const [scope, setScope] = useState<NotebookScope>(readStoredScope);
  const [query, setQuery] = useState('');
  const [appliedQuery, setAppliedQuery] = useState('');
  const [page, setPage] = useState(1);

  const [actionError, setActionError] = useState<unknown>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [menuId, setMenuId] = useState<string | null>(null);
  const [panel, setPanel] = useState<{ notebook: NotebookSummary; mode: PanelMode } | null>(null);

  const [formMode, setFormMode] = useState<'create' | 'edit' | null>(null);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [formTitle, setFormTitle] = useState('');
  const [formDescription, setFormDescription] = useState('');
  const [formSlug, setFormSlug] = useState('');
  const [formVisibility, setFormVisibility] = useState<NotebookVisibility>('private');
  const [formSubmitted, setFormSubmitted] = useState(false);

  const effectiveScope: NotebookScope = !signedIn && scope !== 'public' ? 'public' : scope;
  const effectiveFormMode = signedIn ? formMode : null;
  const effectivePanel = signedIn ? panel : null;
  const userId = user?.id ?? null;

  const tabs = TABS.filter((tab) => !tab.needsAccount || signedIn);

  const listKey = ['notebooks', userId, signedIn, effectiveScope, appliedQuery] as const;
  const notebooksQuery = useQuery({
    queryKey: [...listKey, page] as const,
    queryFn: ({ signal }) =>
      notebookApi.list(
        effectiveScope,
        { search: appliedQuery, page, pageSize: PAGE_SIZE },
        signal,
      ),
    placeholderData: (previous, source) =>
      listKey.every((value, index) => source?.queryKey[index] === value) ? previous : undefined,
  });

  const [clampedData, setClampedData] = useState<typeof notebooksQuery.data>();
  if (notebooksQuery.data !== clampedData) {
    setClampedData(notebooksQuery.data);
    const data = notebooksQuery.data;
    if (data && !notebooksQuery.isPlaceholderData && data.items.length === 0 && page > 1) {
      const targetPage = Math.max(1, data.totalPages);
      if (targetPage !== page) {
        setPage(targetPage);
      }
    }
  }

  const saveMutation = useMutation({
    mutationFn: async (payload: {
      creating: boolean;
      id: string | null;
      title: string;
      description: string | null;
      slug: string;
      visibility: NotebookVisibility;
    }) => {
      if (payload.creating) {
        await notebookApi.create({
          title: payload.title,
          description: payload.description,
          slug: payload.slug,
          visibility: payload.visibility,
        });
        return true;
      }

      if (payload.id) {
        await notebookApi.update(payload.id, {
          title: payload.title,
          description: payload.description,
        });
      }

      return false;
    },
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ['notebooks'] });
    },
  });

  const actionMutation = useMutation({
    mutationFn: async (payload: { id: string; run: () => Promise<unknown> }) => payload.run(),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['notebooks'] });
    },
    onError: (error) => {
      setActionError(error);
    },
    onSettled: () => {
      setBusyId(null);
    },
  });

  useEffect(() => {
    return () => {
      if (searchTimerRef.current !== null) {
        clearTimeout(searchTimerRef.current);
      }
    };
  }, []);

  useEffect(() => {
    const onKeyDown = (event: KeyboardEvent) => {
      if (event.key === 'Escape' && menuId !== null) {
        setMenuId(null);
        return;
      }

      if (effectiveFormMode !== null || effectivePanel !== null) {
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
        (event.metaKey || event.ctrlKey) && !event.altKey && event.key.toLowerCase() === 'k';

      if (typing || (!slashShortcut && !searchPaletteShortcut)) {
        return;
      }

      event.preventDefault();
      searchInputRef.current?.focus();
    };

    const onDocumentClick = (event: MouseEvent) => {
      if (
        menuId !== null &&
        event.target instanceof Element &&
        !event.target.closest('[data-card-menu]')
      ) {
        setMenuId(null);
      }
    };

    document.addEventListener('keydown', onKeyDown);
    document.addEventListener('click', onDocumentClick);

    return () => {
      document.removeEventListener('keydown', onKeyDown);
      document.removeEventListener('click', onDocumentClick);
    };
  }, [menuId, effectiveFormMode, effectivePanel]);

  const result = notebooksQuery.data ?? null;
  const loading = notebooksQuery.isFetching;
  const loadFailure = notebooksQuery.isError ? describeProblem(notebooksQuery.error, t) : null;
  const actionFailure = actionError ? describeProblem(actionError, t) : null;
  const items = result?.items ?? [];
  const totalPages = result?.totalPages ?? 0;
  const emptyKey: MessageKey = appliedQuery ? 'notebooks.emptySearch' : EMPTY_KEYS[effectiveScope];

  function cancelSearchTimer(): void {
    if (searchTimerRef.current !== null) {
      clearTimeout(searchTimerRef.current);
      searchTimerRef.current = null;
    }
  }

  function applySearch(nextValue: string): void {
    setPage(1);
    setAppliedQuery(nextValue.trim());
  }

  function handleSearchInput(event: ChangeEvent<HTMLInputElement>): void {
    const value = event.target.value;
    setQuery(value);
    cancelSearchTimer();
    searchTimerRef.current = setTimeout(() => applySearch(value), SEARCH_DELAY_MS);
  }

  function clearSearch(): void {
    cancelSearchTimer();
    setQuery('');
    searchInputRef.current?.focus();
    applySearch('');
  }

  function handleSearchSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    cancelSearchTimer();
    applySearch(query);
  }

  function selectScope(nextScope: NotebookScope): void {
    if (effectiveScope === nextScope) {
      return;
    }

    setScope(nextScope);
    rememberScope(nextScope);
    setPage(1);
    setConfirmingId(null);
    setMenuId(null);
    setPanel(null);
    setActionError(null);
  }

  function resetForm(): void {
    setEditingId(null);
    setFormTitle('');
    setFormDescription('');
    setFormSlug('');
    setFormSubmitted(false);
    saveMutation.reset();
    slugTouchedRef.current = false;
  }

  function openCreate(): void {
    setPanel(null);
    resetForm();
    setFormMode('create');
    setFormVisibility('private');
  }

  function openEdit(notebook: NotebookSummary): void {
    setMenuId(null);
    setPanel(null);
    resetForm();
    setFormMode('edit');
    setEditingId(notebook.id);
    setFormTitle(notebook.title);
    setFormDescription(notebook.description ?? '');
  }

  function closeForm(): void {
    saveMutation.reset();
    setFormMode(null);
    setEditingId(null);
  }

  function openPanel(notebook: NotebookSummary, mode: PanelMode): void {
    setMenuId(null);
    closeForm();
    setPanel({ notebook, mode });
  }

  function handleFormTitle(event: ChangeEvent<HTMLInputElement>): void {
    const value = event.target.value;
    setFormTitle(value);

    if (effectiveFormMode === 'create' && !slugTouchedRef.current) {
      setFormSlug(slugify(value));
    }
  }

  function handleFormSlug(event: ChangeEvent<HTMLInputElement>): void {
    slugTouchedRef.current = true;
    setFormSlug(event.target.value);
  }

  function handleSubmitForm(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    setFormSubmitted(true);

    const creating = effectiveFormMode === 'create';
    const nextTitle = formTitle.trim();
    const nextSlug = formSlug.trim();
    const nextTitleInvalid = !nextTitle || nextTitle.length > MAX_TITLE;
    const nextDescriptionInvalid = formDescription.trim().length > MAX_DESCRIPTION;
    const nextSlugInvalid =
      creating && (nextSlug.length > MAX_SLUG || !SLUG_PATTERN.test(nextSlug));

    if (nextTitleInvalid || nextDescriptionInvalid || nextSlugInvalid || saveMutation.isPending) {
      return;
    }

    saveMutation.mutate(
      {
        creating,
        id: editingId,
        title: nextTitle,
        description: formDescription.trim() || null,
        slug: nextSlug,
        visibility: formVisibility,
      },
      {
        onSuccess: (created) => {
          if (created) {
            setScope('mine');
            rememberScope('mine');
            setPage(1);
          }
          closeForm();
        },
      },
    );
  }

  function runAction(id: string, run: () => Promise<unknown>): void {
    setMenuId(null);
    if (busyId !== null) {
      return;
    }

    setBusyId(id);
    setActionError(null);
    setConfirmingId(null);
    actionMutation.mutate({ id, run });
  }

  function formatDate(value: string): string {
    return new Date(value).toLocaleDateString(locale === 'zh' ? 'zh-CN' : 'en-US', {
      year: 'numeric',
      month: 'short',
      day: 'numeric',
    });
  }

  return (
    <div className="flex flex-1 flex-col">
      <section className="mx-auto flex w-full max-w-5xl flex-1 flex-col px-4 pt-4 pb-16 sm:pt-6">
        <div className="mx-auto w-full max-w-xl text-center">
          {!signedIn && (
            <h1 className="bg-linear-to-r from-brand-1 via-brand-2 to-brand-3 bg-clip-text pt-2 pb-1 text-3xl font-bold tracking-tight text-transparent sm:pt-4 sm:text-4xl">
              SharpNote
            </h1>
          )}

          <form className={`w-full ${signedIn ? '' : 'mt-6'}`} onSubmit={handleSearchSubmit}>
            <label className="flex items-center gap-3 rounded-full border border-line-strong bg-card/75 px-5 py-3 text-left shadow-xs backdrop-blur-md transition-[border-color,box-shadow,background-color] hover:border-primary/60 focus-within:border-primary focus-within:bg-card focus-within:ring-3 focus-within:ring-primary/20 sm:py-3.5">
              <svg
                className="h-5 w-5 shrink-0 text-muted"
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

              <input
                ref={searchInputRef}
                type="search"
                className="min-w-0 flex-1 appearance-none bg-transparent text-base text-ink outline-none placeholder:text-muted [&::-webkit-search-cancel-button]:appearance-none [&::-webkit-search-decoration]:appearance-none"
                value={query}
                onChange={handleSearchInput}
                placeholder={t('home.searchPlaceholder')}
                aria-label={t('home.searchPlaceholder')}
              />

              {query ? (
                <button
                  className="shrink-0 cursor-pointer rounded-full p-1 text-muted transition-colors hover:bg-ink/5 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
                  type="button"
                  onClick={clearSearch}
                  aria-label={t('home.searchClear')}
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
              ) : (
                <kbd
                  aria-hidden="true"
                  className="hidden rounded-md border border-line-strong/40 bg-ink/5 px-1.5 py-0.5 font-mono text-[0.6875rem] leading-none text-muted sm:inline"
                >
                  /
                </kbd>
              )}
            </label>
          </form>
        </div>

        <div className="mt-8 flex flex-wrap items-center gap-3">
          <div
            className="flex items-center gap-5 overflow-x-auto border-b border-ink/10"
            role="tablist"
            aria-label={t('notebooks.tabs')}
          >
            {tabs.map((tab) => {
              const selected = effectiveScope === tab.scope;
              return (
                <button
                  key={tab.scope}
                  className="relative flex-none cursor-pointer pb-2.5 text-[0.8125rem] font-medium whitespace-nowrap transition-colors focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary after:absolute after:inset-x-0 after:bottom-0 after:h-0.5 after:rounded-full after:bg-primary after:transition-opacity aria-selected:text-ink aria-selected:after:opacity-100 aria-[selected=false]:text-muted aria-[selected=false]:hover:text-ink aria-[selected=false]:after:opacity-0"
                  type="button"
                  role="tab"
                  aria-selected={selected}
                  onClick={() => selectScope(tab.scope)}
                >
                  {t(tab.label)}
                </button>
              );
            })}
          </div>

          {signedIn ? (
            <button className="btn btn--tonal ml-auto" type="button" onClick={openCreate}>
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
              {t('notebooks.new')}
            </button>
          ) : (
            <p className="ml-auto text-sm text-muted">{t('notebooks.signInHint')}</p>
          )}
        </div>

        {effectiveFormMode && (
          <NotebookFormModal
            mode={effectiveFormMode}
            title={formTitle}
            description={formDescription}
            slug={formSlug}
            visibility={formVisibility}
            submitted={formSubmitted}
            pending={saveMutation.isPending}
            error={saveMutation.error}
            onTitleChange={handleFormTitle}
            onDescriptionChange={setFormDescription}
            onSlugChange={handleFormSlug}
            onVisibilityChange={setFormVisibility}
            onSubmit={handleSubmitForm}
            onClose={closeForm}
          />
        )}

        {effectivePanel && (
          <NotebookPanel
            key={`${effectivePanel.notebook.id}-${effectivePanel.mode}`}
            notebook={effectivePanel.notebook}
            mode={effectivePanel.mode}
            onClose={() => setPanel(null)}
            onChanged={() => void queryClient.invalidateQueries({ queryKey: ['notebooks'] })}
          />
        )}

        {actionFailure && (
          <p
            className="mt-4 rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
            role="alert"
          >
            {actionFailure.message}
          </p>
        )}

        {effectiveScope === 'shared' && user && (
          <NotebookInvitations key={user.id} userId={user.id} />
        )}

        <div className="mt-4 flex-1" aria-busy={loading}>
          {loadFailure ? (
            <div className="flex flex-col items-center gap-3 py-12 text-center">
              <p
                className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
                role="alert"
              >
                {loadFailure.message}
              </p>
              <button
                className="btn btn--tonal"
                type="button"
                onClick={() => void notebooksQuery.refetch()}
              >
                {t('notebooks.retry')}
              </button>
            </div>
          ) : result === null ? (
            <>
              <span className="sr-only" role="status">
                {t('notebooks.loading')}
              </span>
              <ul aria-hidden="true" className="grid gap-4 sm:grid-cols-2 lg:grid-cols-3">
                {Array.from({ length: SKELETON_COUNT }, (_, index) => (
                  <li
                    key={index}
                    className="flex flex-col gap-3 rounded-2xl border border-line-strong/25 bg-card/70 p-4 backdrop-blur-md"
                  >
                    <div className="flex items-start gap-3">
                      <div className="skeleton-bar h-9 w-9 shrink-0 rounded-xl" />
                      <div className="flex flex-1 flex-col gap-2 pt-0.5">
                        <div className="skeleton-bar h-4 w-3/4 rounded-md" />
                        <div className="skeleton-bar h-3 w-1/2 rounded-md" />
                      </div>
                      <div className="skeleton-bar h-5 w-14 shrink-0 rounded-full" />
                    </div>
                    <div className="flex flex-col gap-1.5 pt-1">
                      <div className="skeleton-bar h-3.5 w-full rounded-md" />
                      <div className="skeleton-bar h-3.5 w-4/5 rounded-md" />
                    </div>
                    <div className="mt-2 border-t border-ink/6 pt-2.5">
                      <div className="skeleton-bar h-3 w-1/3 rounded-md" />
                    </div>
                  </li>
                ))}
              </ul>
            </>
          ) : items.length === 0 ? (
            <div className="mx-auto my-6 flex max-w-md flex-col items-center gap-3 rounded-2xl border border-dashed border-line-strong/45 bg-card/55 px-6 py-12 text-center backdrop-blur-sm">
              <span className="flex h-11 w-11 items-center justify-center rounded-2xl bg-primary/12 text-primary">
                <EmptyStateIcon scope={effectiveScope} searching={Boolean(appliedQuery)} />
              </span>
              <p className="text-sm text-muted">{t(emptyKey)}</p>
              {appliedQuery ? (
                <button className="btn btn--tonal mt-1" type="button" onClick={clearSearch}>
                  {t('home.searchClear')}
                </button>
              ) : (
                effectiveScope === 'mine' &&
                signedIn && (
                  <button className="btn btn--tonal mt-1" type="button" onClick={openCreate}>
                    {t('notebooks.new')}
                  </button>
                )
              )}
            </div>
          ) : (
            <>
              <ul
                className={`grid gap-4 transition-opacity sm:grid-cols-2 lg:grid-cols-3 ${loading ? 'opacity-60' : ''}`}
              >
                {items.map((notebook) => (
                  <NotebookCard
                    key={notebook.id}
                    notebook={notebook}
                    effectiveScope={effectiveScope}
                    menuOpen={menuId === notebook.id}
                    confirming={confirmingId === notebook.id}
                    busy={busyId !== null || notebooksQuery.isPlaceholderData}
                    formattedDate={formatDate(notebook.updatedAtUtc)}
                    onToggleMenu={() =>
                      setMenuId((current) => (current === notebook.id ? null : notebook.id))
                    }
                    onCloseMenu={() => setMenuId(null)}
                    onEdit={() => openEdit(notebook)}
                    onOpenPanel={(mode) => openPanel(notebook, mode)}
                    onRunAction={(run) => runAction(notebook.id, run)}
                    onRequestConfirmation={() => {
                      setMenuId(null);
                      setConfirmingId(notebook.id);
                    }}
                    onCancelConfirm={() => setConfirmingId(null)}
                  />
                ))}
              </ul>

              {totalPages > 1 && (
                <nav className="mt-6 flex items-center justify-center gap-3">
                  <button
                    className="btn btn--tonal"
                    type="button"
                    disabled={page <= 1 || loading}
                    onClick={() => setPage(page - 1)}
                  >
                    {t('notebooks.prev')}
                  </button>
                  <span className="text-sm text-muted">
                    {t('notebooks.pageOf', { page, total: totalPages })}
                  </span>
                  <button
                    className="btn btn--tonal"
                    type="button"
                    disabled={page >= totalPages || loading}
                    onClick={() => setPage(page + 1)}
                  >
                    {t('notebooks.next')}
                  </button>
                </nav>
              )}
            </>
          )}
        </div>
      </section>
    </div>
  );
}
