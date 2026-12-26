import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import { useNavigate, useSearchParams } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem } from '@core/http/api-problem';
import { evictNotebookCaches as evictNotebookPageCaches } from '@core/query/notebook-cache';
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
import { handleRovingKeyDown } from '@core/ui/roving-focus';
import { useDismissibleMenu } from '@core/ui/use-dismissible-menu';
import { DeleteNotebookDialog } from './DeleteNotebookDialog';
import { NotebookCard } from './NotebookCard';

const PAGE_SIZE = 12;
const SEARCH_DELAY_MS = 300;
const SKELETON_COUNT = 6;
const VALID_SCOPES: ReadonlySet<NotebookScope> = new Set(['mine', 'shared', 'public', 'trash']);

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

const EMPTY_KEYS: Readonly<Record<NotebookScope, MessageKey>> = {
  mine: 'notebooks.emptyMine',
  shared: 'notebooks.emptyShared',
  public: 'notebooks.emptyPublic',
  trash: 'notebooks.emptyTrash',
};

function parseScope(raw: string | null, signedIn: boolean): NotebookScope {
  if (!signedIn) {
    return 'public';
  }
  if (raw && VALID_SCOPES.has(raw as NotebookScope)) {
    return raw as NotebookScope;
  }
  return 'mine';
}

function parsePage(raw: string | null): number {
  if (!raw) {
    return 1;
  }
  const value = Number.parseInt(raw, 10);
  return Number.isFinite(value) && value >= 1 ? value : 1;
}

function buildSearchParams(
  tab: NotebookScope,
  q: string,
  page: number,
  defaultTab: NotebookScope,
): URLSearchParams {
  const next = new URLSearchParams();
  if (tab !== defaultTab) {
    next.set('tab', tab);
  }
  const trimmed = q.trim();
  if (trimmed) {
    next.set('q', trimmed);
  }
  if (page > 1) {
    next.set('page', String(page));
  }
  return next;
}

function EmptyStateIcon({ scope, searching }: { scope: NotebookScope; searching: boolean }) {
  if (searching) {
    return (
      <svg className="h-5 w-5" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.7} strokeLinecap="round" aria-hidden="true">
        <circle cx="11" cy="11" r="7" />
        <path d="m20 20-3.6-3.6" />
      </svg>
    );
  }
  if (scope === 'public') {
    return (
      <svg className="h-5 w-5" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.7} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <circle cx="12" cy="12" r="9" />
        <path d="M3.6 9h16.8M3.6 15h16.8M12 3a14 14 0 0 1 0 18M12 3a14 14 0 0 0 0 18" />
      </svg>
    );
  }
  if (scope === 'shared') {
    return (
      <svg className="h-5 w-5" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.7} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2" />
        <circle cx="9" cy="7" r="4" />
        <path d="M22 21v-2a4 4 0 0 0-3-3.87M16 3.13a4 4 0 0 1 0 7.75" />
      </svg>
    );
  }
  if (scope === 'trash') {
    return (
      <svg className="h-5 w-5" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.7} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
        <path d="M3 6h18M8 6V4h8v2M19 6v14a2 2 0 0 1-2 2H7a2 2 0 0 1-2-2V6" />
      </svg>
    );
  }
  return (
    <svg className="h-5 w-5" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.7} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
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
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const queryClient = useQueryClient();

  const searchInputRef = useRef<HTMLInputElement>(null);
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const searchTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);

  const defaultTab: NotebookScope = signedIn ? 'mine' : 'public';
  const effectiveScope = parseScope(searchParams.get('tab'), signedIn);
  const appliedQuery = (searchParams.get('q') ?? '').trim();
  const page = parsePage(searchParams.get('page'));

  const [queryInput, setQueryInput] = useState(appliedQuery);
  const [syncedQuery, setSyncedQuery] = useState(appliedQuery);
  if (appliedQuery !== syncedQuery) {
    setSyncedQuery(appliedQuery);
    setQueryInput(appliedQuery);
  }

  const [actionError, setActionError] = useState<unknown>(null);
  const [busyId, setBusyId] = useState<string | null>(null);
  const [refreshing, setRefreshing] = useState(false);
  const [confirmingId, setConfirmingId] = useState<string | null>(null);
  const [publishingNotebook, setPublishingNotebook] = useState<NotebookSummary | null>(null);
  const [deletingNotebook, setDeletingNotebook] = useState<NotebookSummary | null>(null);
  const [menuId, setMenuId] = useState<string | null>(null);
  const [searchModalOpen, setSearchModalOpen] = useState(false);
  const [panel, setPanel] = useState<{ notebook: NotebookSummary; mode: PanelMode } | null>(null);
  const [formState, setFormState] = useState<
    { mode: 'create' } | { mode: 'edit'; notebook: NotebookSummary } | null
  >(null);

  const effectiveFormState = signedIn ? formState : null;
  const effectivePanel = signedIn ? panel : null;
  const userId = user?.id ?? null;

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

  useEffect(() => {
    const data = notebooksQuery.data;
    if (data && !notebooksQuery.isPlaceholderData && data.items.length === 0 && page > 1) {
      const targetPage = Math.max(1, data.totalPages);
      if (targetPage !== page) {
        setSearchParams(buildSearchParams(effectiveScope, appliedQuery, targetPage, defaultTab), {
          replace: true,
        });
      }
    }
  }, [notebooksQuery.data, notebooksQuery.isPlaceholderData, page, effectiveScope, appliedQuery, defaultTab, setSearchParams]);

  function cancelSearchTimer(): void {
    if (searchTimerRef.current !== null) {
      clearTimeout(searchTimerRef.current);
      searchTimerRef.current = null;
    }
  }

  useEffect(() => {
    return () => cancelSearchTimer();
  }, [searchParams]);

  function evictNotebookCaches(notebook: NotebookSummary): void {
    evictNotebookPageCaches(queryClient, notebook.id);
    queryClient.removeQueries({
      predicate: (query) =>
        query.queryKey[0] === 'notebook-by-url' &&
        query.queryKey[3] === notebook.ownerUserName &&
        query.queryKey[4] === notebook.slug,
    });
  }

  function invalidateNotebooks() {
    return Promise.all([
      queryClient.invalidateQueries({ queryKey: ['notebooks'] }),
      queryClient.invalidateQueries({ queryKey: ['notes-search'] }),
    ]);
  }

  const saveMutation = useMutation({
    mutationFn: async (payload: {
      creating: boolean;
      id: string | null;
      title: string;
      description: string | null;
      icon: string | null;
      slug: string | null;
    }) => {
      if (payload.creating) {
        return notebookApi.create({
          title: payload.title,
          description: payload.description,
          icon: payload.icon,
          slug: payload.slug,
        });
      }

      if (payload.id) {
        return notebookApi.update(payload.id, {
          title: payload.title,
          description: payload.description,
          icon: payload.icon,
        });
      }

      return null;
    },
    onSuccess: () => {
      void invalidateNotebooks();
    },
  });

  const actionMutation = useMutation({
    mutationFn: async (payload: {
      id: string;
      run: () => Promise<unknown>;
      evict?: NotebookSummary;
    }) => payload.run(),
    onSuccess: async (_data, variables) => {
      if (variables.evict) {
        evictNotebookCaches(variables.evict);
      }
      await invalidateNotebooks();
    },
    onError: (error) => {
      setActionError(error);
    },
    onSettled: () => {
      setBusyId(null);
    },
  });

  const deleteMutation = useMutation({
    mutationFn: (notebook: NotebookSummary) => notebookApi.delete(notebook.id),
    onSuccess: async (_data, notebook) => {
      setDeletingNotebook(null);
      evictNotebookCaches(notebook);
      await invalidateNotebooks();
    },
  });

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
        signedIn && (event.metaKey || event.ctrlKey) && !event.altKey && event.key.toLowerCase() === 'k';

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
  }, [effectiveFormState, effectivePanel, deletingNotebook, publishingNotebook, searchModalOpen, signedIn]);

  const result = notebooksQuery.data ?? null;
  const loading = notebooksQuery.isFetching;
  const isRefreshing = refreshing || loading;
  const loadFailure = notebooksQuery.isError ? describeProblem(notebooksQuery.error, t) : null;
  const actionFailure = actionError ? describeProblem(actionError, t) : null;
  const items = result?.items ?? [];
  const totalPages = result?.totalPages ?? 0;
  const emptyKey: MessageKey = appliedQuery ? 'notebooks.emptySearch' : EMPTY_KEYS[effectiveScope];

  function applySearch(nextValue: string): void {
    const trimmed = nextValue.trim();
    if (trimmed === appliedQuery && page === 1) {
      return;
    }
    setSearchParams(buildSearchParams(effectiveScope, trimmed, 1, defaultTab), {
      replace: true,
    });
  }

  function handleSearchInput(event: ChangeEvent<HTMLInputElement>): void {
    const value = event.target.value;
    setQueryInput(value);
    cancelSearchTimer();
    searchTimerRef.current = setTimeout(() => applySearch(value), SEARCH_DELAY_MS);
  }

  function clearSearch(): void {
    cancelSearchTimer();
    setQueryInput('');
    searchInputRef.current?.focus();
    applySearch('');
  }

  function handleSearchSubmit(event: FormEvent<HTMLFormElement>): void {
    event.preventDefault();
    cancelSearchTimer();
    applySearch(queryInput);
  }

  function selectScope(nextScope: NotebookScope): void {
    if (effectiveScope === nextScope) {
      return;
    }

    cancelSearchTimer();
    setQueryInput('');
    setConfirmingId(null);
    setMenuId(null);
    setPanel(null);
    setActionError(null);
    setSearchParams(buildSearchParams(nextScope, '', 1, defaultTab));
  }

  function goToPage(nextPage: number): void {
    setSearchParams(buildSearchParams(effectiveScope, appliedQuery, nextPage, defaultTab));
  }

  async function handleRefresh(): Promise<void> {
    setRefreshing(true);
    try {
      await invalidateNotebooks();
    } finally {
      setRefreshing(false);
    }
  }

  function openCreate(): void {
    setPanel(null);
    saveMutation.reset();
    setFormState({ mode: 'create' });
  }

  function openEdit(notebook: NotebookSummary): void {
    setMenuId(null);
    setPanel(null);
    saveMutation.reset();
    setFormState({ mode: 'edit', notebook });
  }

  function closeForm(): void {
    saveMutation.reset();
    setFormState(null);
  }

  function openPanel(notebook: NotebookSummary, mode: PanelMode): void {
    setMenuId(null);
    closeForm();
    setPanel({ notebook, mode });
  }

  function handleSubmitForm(values: NotebookFormValues): void {
    if (!effectiveFormState || saveMutation.isPending) {
      return;
    }

    const creating = effectiveFormState.mode === 'create';
    saveMutation.mutate(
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
            cancelSearchTimer();
            setQueryInput('');
            void navigate(`/n/${encodeURIComponent(saved.ownerUserName)}/${encodeURIComponent(saved.slug)}`);
          }
        },
      },
    );
  }

  function runAction(id: string, run: () => Promise<unknown>, evict?: NotebookSummary): void {
    setMenuId(null);
    if (busyId !== null) {
      return;
    }

    setBusyId(id);
    setActionError(null);
    setConfirmingId(null);
    actionMutation.mutate({ id, run, evict });
  }

  function handleSelectSearchHit(hit: SearchNoteHit): void {
    setSearchModalOpen(false);
    const url = `/n/${encodeURIComponent(hit.ownerUserName)}/${encodeURIComponent(hit.notebookSlug)}/${encodeURIComponent(hit.pageSlug)}`;
    void navigate(url, hit.blockId ? { state: { revealBlockId: hit.blockId } } : undefined);
  }

  const [nowMs, setNowMs] = useState(() => Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => setNowMs(Date.now()), 60_000);
    return () => window.clearInterval(timer);
  }, []);

  function formatDate(value: string): string {
    const timestamp = Date.parse(value);
    if (Number.isNaN(timestamp)) {
      return value;
    }

    const diffSeconds = Math.round((timestamp - nowMs) / 1000);
    const absSeconds = Math.abs(diffSeconds);
    const lang = locale === 'zh' ? 'zh-CN' : 'en-US';

    if (absSeconds < 60) {
      return locale === 'zh' ? '刚刚' : 'just now';
    }

    const rtf = new Intl.RelativeTimeFormat(lang, { style: 'short', numeric: 'always' });
    const absMinutes = Math.round(absSeconds / 60);
    if (absMinutes < 60) {
      return rtf.format(Math.round(diffSeconds / 60), 'minute');
    }

    const absHours = Math.round(absMinutes / 60);
    if (absHours < 24) {
      return rtf.format(Math.round(diffSeconds / 3600), 'hour');
    }

    const absDays = Math.round(absHours / 24);
    if (absDays < 30) {
      return rtf.format(Math.round(diffSeconds / 86400), 'day');
    }

    const absMonths = Math.round(absDays / 30);
    if (absMonths < 12) {
      return rtf.format(Math.round(diffSeconds / (86400 * 30)), 'month');
    }

    return rtf.format(Math.round(diffSeconds / (86400 * 365)), 'year');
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

          <search>
            <form className={`w-full ${signedIn ? '' : 'mt-6'}`} onSubmit={handleSearchSubmit}>
              <label className="flex items-center gap-3 rounded-full border border-line-strong bg-card/75 px-5 py-3 text-left shadow-xs backdrop-blur-md transition-[border-color,box-shadow,background-color] hover:border-primary/60 focus-within:border-primary focus-within:bg-card focus-within:ring-3 focus-within:ring-primary/20 sm:py-3.5">
                <svg className="h-5 w-5 shrink-0 text-muted" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={1.8} strokeLinecap="round" aria-hidden="true">
                  <circle cx="11" cy="11" r="7" />
                  <path d="m20 20-3.6-3.6" />
                </svg>

                <input
                  ref={searchInputRef}
                  type="search"
                  className="min-w-0 flex-1 appearance-none bg-transparent text-base text-ink outline-none placeholder:text-muted [&::-webkit-search-cancel-button]:appearance-none [&::-webkit-search-decoration]:appearance-none"
                  value={queryInput}
                  onChange={handleSearchInput}
                  placeholder={t('home.searchPlaceholder')}
                  aria-label={t('home.searchPlaceholder')}
                />

                {queryInput ? (
                  <button
                    className="shrink-0 cursor-pointer rounded-full p-1 text-muted transition-colors hover:bg-ink/5 hover:text-ink focus-visible:outline-2 focus-visible:outline-offset-2 focus-visible:outline-primary"
                    type="button"
                    onClick={clearSearch}
                    aria-label={t('home.searchClear')}
                  >
                    <svg className="h-4 w-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2} strokeLinecap="round" aria-hidden="true">
                      <path d="M18 6 6 18M6 6l12 12" />
                    </svg>
                  </button>
                ) : (
                  <kbd aria-hidden="true" className="hidden rounded-md border border-line-strong/40 bg-ink/5 px-1.5 py-0.5 font-mono text-[0.6875rem] leading-none text-muted sm:inline">
                    /
                  </kbd>
                )}
              </label>
            </form>
          </search>
        </div>

        <div className="mt-8 flex flex-wrap items-center gap-3">
          {signedIn && (
            <div
              className="flex max-w-full items-center gap-3.5 overflow-x-auto border-b border-ink/10 sm:gap-5"
              role="tablist"
              aria-label={t('notebooks.tabs')}
            >
              {TABS.map((tab, index) => {
                const selected = effectiveScope === tab.scope;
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
                    onClick={() => selectScope(tab.scope)}
                    onKeyDown={(event) =>
                      handleRovingKeyDown(event, TABS.length, index, (next) => {
                        const nextTab = TABS[next];
                        if (nextTab) {
                          selectScope(nextTab.scope);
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
                  <svg className="h-4 w-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2} strokeLinecap="round" aria-hidden="true">
                    <circle cx="11" cy="11" r="7" />
                    <path d="m20 20-3.6-3.6" />
                  </svg>
                  <span className="hidden sm:inline">{t('home.globalSearch')}</span>
                </button>
                <button
                  type="button"
                  className="btn btn--icon"
                  aria-label={t('notebooks.refresh')}
                  title={t('notebooks.refresh')}
                  disabled={isRefreshing}
                  onClick={() => void handleRefresh()}
                >
                  <svg className={`h-4 w-4 ${isRefreshing ? 'animate-spin' : ''}`} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <path d="M20 11a8 8 0 0 0-14.6-4.6L4 8M4 4v4h4M4 13a8 8 0 0 0 14.6 4.6L20 16m0 4v-4h-4" />
                  </svg>
                </button>
                <button className="btn btn--tonal" type="button" onClick={openCreate}>
                  <svg className="h-4 w-4" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2} strokeLinecap="round" aria-hidden="true">
                    <path d="M12 5v14M5 12h14" />
                  </svg>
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
                  disabled={isRefreshing}
                  onClick={() => void handleRefresh()}
                >
                  <svg className={`h-4 w-4 ${isRefreshing ? 'animate-spin' : ''}`} viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth={2} strokeLinecap="round" strokeLinejoin="round" aria-hidden="true">
                    <path d="M20 11a8 8 0 0 0-14.6-4.6L4 8M4 4v4h4M4 13a8 8 0 0 0 14.6 4.6L20 16m0 4v-4h-4" />
                  </svg>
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
            pending={saveMutation.isPending}
            error={saveMutation.error}
            onSubmit={handleSubmitForm}
            onReload={() => {
              void invalidateNotebooks();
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
            onChanged={() => void invalidateNotebooks()}
          />
        )}

        {publishingNotebook && (
          <ConfirmModal
            title={t('notebooks.publishTitle')}
            subtitle={publishingNotebook.title}
            body={<p className="text-sm text-ink">{t('notebooks.confirmPublish')}</p>}
            cancelLabel={t('notebooks.cancel')}
            confirmLabel={t('notebooks.publishAction')}
            pending={busyId === publishingNotebook.id}
            onCancel={() => setPublishingNotebook(null)}
            onConfirm={() => {
              const target = publishingNotebook;
              setPublishingNotebook(null);
              runAction(target.id, () => notebookApi.changeVisibility(target.id, 'public'));
            }}
          />
        )}

        {deletingNotebook && (
          <DeleteNotebookDialog
            title={deletingNotebook.title}
            pending={deleteMutation.isPending}
            error={deleteMutation.error}
            onClose={() => {
              deleteMutation.reset();
              setDeletingNotebook(null);
            }}
            onConfirm={() => deleteMutation.mutate(deletingNotebook)}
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
          aria-labelledby={signedIn ? `home-tab-${effectiveScope}` : undefined}
        >
          {actionFailure && (
            <p
              className="mt-4 rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
              role="alert"
            >
              {actionFailure.message}
            </p>
          )}

          <div className="mt-4 flex-1" aria-busy={loading}>
            {loadFailure ? (
              <div className="flex flex-col items-center gap-3 py-12 text-center">
                <p className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft" role="alert">
                  {loadFailure.message}
                </p>
                <button className="btn btn--tonal" type="button" onClick={() => void notebooksQuery.refetch()}>
                  {t('notebooks.retry')}
                </button>
              </div>
            ) : result === null ? (
              <>
                <span className="sr-only" role="status">
                  {t('notebooks.loading')}
                </span>
                <ul aria-hidden="true" className="grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-3">
                  {Array.from({ length: SKELETON_COUNT }, (_, index) => (
                    <li key={index} className="flex flex-col gap-3 rounded-2xl border border-line-strong/25 bg-card/70 p-4 backdrop-blur-md">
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
                <ul className={`grid grid-cols-1 gap-2.5 transition-opacity sm:grid-cols-2 sm:gap-4 lg:grid-cols-3 ${loading ? 'opacity-60' : ''}`}>
                  {items.map((notebook) => (
                    <NotebookCard
                      key={notebook.id}
                      notebook={notebook}
                      effectiveScope={effectiveScope}
                      menuOpen={menuId === notebook.id}
                      confirming={confirmingId === notebook.id}
                      busy={busyId !== null || notebooksQuery.isPlaceholderData}
                      formattedDate={formatDate(
                        effectiveScope === 'trash'
                          ? (notebook.trashedAtUtc ?? notebook.lastActivityAtUtc)
                          : notebook.lastActivityAtUtc,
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
                        deleteMutation.reset();
                        setDeletingNotebook(notebook);
                      }}
                      onRunAction={(run, evictCaches) =>
                        runAction(notebook.id, run, evictCaches ? notebook : undefined)
                      }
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
                      onClick={() => goToPage(page - 1)}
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
                      onClick={() => goToPage(page + 1)}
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
