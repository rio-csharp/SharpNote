import { keepPreviousData, useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import { useAuth } from '@core/auth/auth-store';
import { describeProblem, type ProblemDescription } from '@core/http/api-problem';
import { useI18nStore, useTranslator, type MessageKey } from '@core/i18n/translator';
import {
  notebookApi,
  type NotebookScope,
  type NotebookSummary,
  type NotebookVisibility,
} from '@core/notebooks/notebook-api';
import { Modal } from './Modal';
import { NotebookInvitations } from './NotebookInvitations';
import { NotebookPanel } from './NotebookPanel';
import { ROLE_KEYS, type PanelMode } from './notebook-roles';

const PAGE_SIZE = 12;
const SEARCH_DELAY_MS = 300;
const MAX_TITLE = 120;
const MAX_DESCRIPTION = 2000;
const MAX_SLUG = 60;
const SLUG_PATTERN = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const SKELETON_COUNT = 6;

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

const VISIBILITIES: readonly NotebookVisibility[] = ['private', 'public'];

const CARD_ACCENTS = [
  'bg-primary/14 text-primary',
  'bg-brand-1/14 text-brand-1',
  'bg-brand-2/14 text-brand-2',
  'bg-brand-3/14 text-brand-3',
] as const;

function notebookAccent(id: string): string {
  let sum = 0;

  for (let index = 0; index < id.length; index += 1) {
    sum = (sum * 31 + id.charCodeAt(index)) >>> 0;
  }

  return CARD_ACCENTS[sum % CARD_ACCENTS.length] ?? CARD_ACCENTS[0];
}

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
  const t = useTranslator();
  const locale = useI18nStore((state) => state.locale);
  const { isAuthenticated: signedIn, user } = useAuth();
  const queryClient = useQueryClient();

  const searchInputRef = useRef<HTMLInputElement>(null);
  const searchTimerRef = useRef<ReturnType<typeof setTimeout> | null>(null);
  const slugTouchedRef = useRef(false);

  const [scope, setScope] = useState<NotebookScope>('public');
  const [query, setQuery] = useState('');
  const [appliedQuery, setAppliedQuery] = useState('');
  const [page, setPage] = useState(1);

  const [actionFailure, setActionFailure] = useState<ProblemDescription | null>(null);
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
  const [formFailure, setFormFailure] = useState<ProblemDescription | null>(null);

  const effectiveScope: NotebookScope = !signedIn && scope !== 'public' ? 'public' : scope;
  const effectiveFormMode = signedIn ? formMode : null;
  const effectivePanel = signedIn ? panel : null;

  const tabs = TABS.filter((tab) => !tab.needsAccount || signedIn);

  const notebooksQuery = useQuery({
    queryKey: ['notebooks', effectiveScope, appliedQuery, page],
    queryFn: async ({ signal }) => {
      const result = await notebookApi.list(
        effectiveScope,
        { search: appliedQuery, page, pageSize: PAGE_SIZE },
        signal,
      );

      if (result.items.length === 0 && result.page > 1) {
        const targetPage = Math.max(1, result.totalPages);
        const clamped = await notebookApi.list(
          effectiveScope,
          { search: appliedQuery, page: targetPage, pageSize: PAGE_SIZE },
          signal,
        );
        queryClient.setQueryData(['notebooks', effectiveScope, appliedQuery, targetPage], clamped);
        setPage(targetPage);
        return clamped;
      }

      return result;
    },
    placeholderData: keepPreviousData,
  });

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
    onSuccess: async (created) => {
      if (created) {
        setScope('mine');
        setPage(1);
      }
      closeForm();
      await queryClient.invalidateQueries({ queryKey: ['notebooks'] });
    },
    onError: (error) => {
      setFormFailure(describeProblem(error, t));
    },
  });

  const actionMutation = useMutation({
    mutationFn: async (payload: { id: string; run: () => Promise<unknown> }) => payload.run(),
    onSuccess: async () => {
      await queryClient.invalidateQueries({ queryKey: ['notebooks'] });
    },
    onError: (error) => {
      setActionFailure(describeProblem(error, t));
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

      const active = document.activeElement;
      const typing =
        active instanceof HTMLInputElement ||
        active instanceof HTMLTextAreaElement ||
        (active instanceof HTMLElement && active.isContentEditable);
      const shortcut =
        event.key === '/' || ((event.metaKey || event.ctrlKey) && event.key.toLowerCase() === 'k');

      if (typing || !shortcut) {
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
  }, [menuId]);

  const result = notebooksQuery.data ?? null;
  const loading = notebooksQuery.isFetching;
  const loadFailure = notebooksQuery.isError ? describeProblem(notebooksQuery.error, t) : null;
  const items = result?.items ?? [];
  const totalPages = result?.totalPages ?? 0;
  const emptyKey: MessageKey = appliedQuery ? 'notebooks.emptySearch' : EMPTY_KEYS[effectiveScope];

  const trimmedTitle = formTitle.trim();
  const titleError =
    !formSubmitted && !trimmedTitle
      ? null
      : !trimmedTitle
        ? t('notebooks.titleRequired')
        : trimmedTitle.length > MAX_TITLE
          ? t('notebooks.titleTooLong', { max: MAX_TITLE })
          : null;

  const descriptionError =
    formDescription.trim().length > MAX_DESCRIPTION
      ? t('notebooks.descriptionTooLong', { max: MAX_DESCRIPTION })
      : null;

  const trimmedSlug = formSlug.trim();
  const slugError =
    !formSubmitted && !trimmedSlug
      ? null
      : trimmedSlug.length <= MAX_SLUG && SLUG_PATTERN.test(trimmedSlug)
        ? null
        : t('notebooks.slugInvalid', { max: MAX_SLUG });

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
    setPage(1);
    setConfirmingId(null);
    setMenuId(null);
    setPanel(null);
    setActionFailure(null);
  }

  function canEdit(notebook: NotebookSummary): boolean {
    return effectiveScope === 'mine' || (effectiveScope === 'shared' && notebook.role !== 'read');
  }

  function hasMenu(notebook: NotebookSummary): boolean {
    return effectiveScope === 'trash' || canEdit(notebook);
  }

  function resetForm(): void {
    setEditingId(null);
    setFormTitle('');
    setFormDescription('');
    setFormSlug('');
    setFormSubmitted(false);
    setFormFailure(null);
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
    setFormFailure(null);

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

    saveMutation.mutate({
      creating,
      id: editingId,
      title: nextTitle,
      description: formDescription.trim() || null,
      slug: nextSlug,
      visibility: formVisibility,
    });
  }

  function runAction(id: string, run: () => Promise<unknown>): void {
    setMenuId(null);
    if (busyId !== null) {
      return;
    }

    setBusyId(id);
    setActionFailure(null);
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
          <Modal
            title={t(
              effectiveFormMode === 'create' ? 'notebooks.formCreate' : 'notebooks.formEdit',
            )}
            onClose={closeForm}
          >
            <form className="flex flex-col gap-3" onSubmit={handleSubmitForm} noValidate>
              <div className="flex flex-col gap-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                  <label htmlFor="nb-title" className="shrink-0 text-xs font-medium text-muted">
                    {t('notebooks.fieldTitle')}
                  </label>
                  {titleError && (
                    <p id="nb-title-error" className="text-right text-xs text-error">
                      {titleError}
                    </p>
                  )}
                </div>
                <input
                  id="nb-title"
                  className="text-input"
                  autoFocus
                  value={formTitle}
                  onChange={handleFormTitle}
                  aria-invalid={titleError !== null}
                  aria-describedby={titleError ? 'nb-title-error' : undefined}
                />
              </div>

              <div className="flex flex-col gap-1.5">
                <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                  <label
                    htmlFor="nb-description"
                    className="shrink-0 text-xs font-medium text-muted"
                  >
                    {t('notebooks.fieldDescription')}
                  </label>
                  {descriptionError && (
                    <p id="nb-description-error" className="text-right text-xs text-error">
                      {descriptionError}
                    </p>
                  )}
                </div>
                <textarea
                  id="nb-description"
                  rows={3}
                  className="text-input h-auto py-2.5"
                  value={formDescription}
                  onChange={(event) => setFormDescription(event.target.value)}
                  aria-invalid={descriptionError !== null}
                  aria-describedby={descriptionError ? 'nb-description-error' : undefined}
                />
              </div>

              {effectiveFormMode === 'create' && (
                <div className="grid gap-3 sm:grid-cols-2">
                  <div className="flex flex-col gap-1.5">
                    <div className="flex flex-wrap items-baseline justify-between gap-x-3 gap-y-0.5">
                      <label htmlFor="nb-slug" className="shrink-0 text-xs font-medium text-muted">
                        {t('notebooks.fieldSlug')}
                      </label>
                      {slugError && (
                        <p id="nb-slug-error" className="text-right text-xs text-error">
                          {slugError}
                        </p>
                      )}
                    </div>
                    <input
                      id="nb-slug"
                      className="text-input font-mono"
                      autoComplete="off"
                      value={formSlug}
                      onChange={handleFormSlug}
                      aria-invalid={slugError !== null}
                      aria-describedby={slugError ? 'nb-slug-error' : undefined}
                    />
                  </div>

                  <div className="flex flex-col gap-1.5">
                    <span className="text-xs font-medium text-muted">
                      {t('notebooks.fieldVisibility')}
                    </span>
                    <div
                      className="flex h-11 items-center gap-1 rounded-xl bg-ink/4 p-1"
                      role="radiogroup"
                    >
                      {VISIBILITIES.map((option) => (
                        <button
                          key={option}
                          className={`btn h-9 flex-1 ${
                            formVisibility === option ? 'btn--filled' : 'btn--text'
                          }`}
                          type="button"
                          role="radio"
                          aria-checked={formVisibility === option}
                          onClick={() => setFormVisibility(option)}
                        >
                          {t(option === 'public' ? 'notebooks.public' : 'notebooks.private')}
                        </button>
                      ))}
                    </div>
                  </div>
                </div>
              )}

              {formFailure && (
                <p
                  className="rounded-xl bg-error-soft px-3 py-2 text-sm text-on-error-soft"
                  role="alert"
                >
                  {formFailure.message}
                  {formFailure.trace && (
                    <span className="mt-0.5 block font-mono text-[0.6875rem] opacity-70">
                      {t('problem.trace', { trace: formFailure.trace })}
                    </span>
                  )}
                </p>
              )}

              <div className="flex justify-end gap-2">
                <button className="btn btn--text" type="button" onClick={closeForm}>
                  {t('notebooks.cancel')}
                </button>
                <button
                  className="btn btn--filled min-w-24"
                  type="submit"
                  disabled={saveMutation.isPending}
                >
                  {effectiveFormMode === 'create'
                    ? saveMutation.isPending
                      ? t('notebooks.creating')
                      : t('notebooks.create')
                    : saveMutation.isPending
                      ? t('notebooks.saving')
                      : t('notebooks.save')}
                </button>
              </div>
            </form>
          </Modal>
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
                  <li
                    key={notebook.id}
                    className="relative flex flex-col rounded-2xl border border-line-strong/35 bg-card p-4 shadow-xs backdrop-blur-md transition-[transform,border-color,background-color,box-shadow] duration-200 hover:border-primary/55 hover:bg-elevated/75 hover:shadow-md motion-safe:hover:-translate-y-0.5"
                  >
                    <article className="flex h-full flex-col gap-3">
                      <div className="flex items-start gap-2.5">
                        <span
                          className={`flex h-9 w-9 shrink-0 items-center justify-center rounded-xl ${notebookAccent(notebook.id)}`}
                          aria-hidden="true"
                        >
                          <svg
                            className="h-4.5 w-4.5"
                            viewBox="0 0 24 24"
                            fill="none"
                            stroke="currentColor"
                            strokeWidth={1.8}
                            strokeLinecap="round"
                            strokeLinejoin="round"
                          >
                            <path d="M4 5.5A2.5 2.5 0 0 1 6.5 3H20v16H6.5A2.5 2.5 0 0 0 4 21.5v-16Z" />
                            <path d="M4 21.5A2.5 2.5 0 0 1 6.5 19H20v2H6.5" />
                          </svg>
                        </span>
                        <div className="min-w-0 flex-1">
                          <h3 className="truncate text-base font-semibold tracking-tight text-ink">
                            {notebook.title}
                          </h3>
                          <p className="truncate font-mono text-xs text-muted">
                            {notebook.ownerUserName}/{notebook.slug}
                          </p>
                        </div>
                        <span
                          className={`shrink-0 rounded-full px-2 py-0.5 text-xs font-medium ${
                            effectiveScope === 'shared' || notebook.visibility === 'public'
                              ? 'bg-primary/14 text-primary'
                              : 'bg-ink/6 text-muted'
                          }`}
                        >
                          {effectiveScope === 'shared'
                            ? notebook.role
                              ? t(ROLE_KEYS[notebook.role])
                              : ''
                            : t(
                                notebook.visibility === 'public'
                                  ? 'notebooks.public'
                                  : 'notebooks.private',
                              )}
                        </span>

                        {hasMenu(notebook) && (
                          <div data-card-menu className="relative -mt-1 -mr-1.5 shrink-0">
                            <button
                              className="btn btn--icon h-8 w-8 bg-transparent"
                              type="button"
                              aria-haspopup="menu"
                              aria-expanded={menuId === notebook.id}
                              aria-label={t('notebooks.menu')}
                              onClick={() =>
                                setMenuId((current) =>
                                  current === notebook.id ? null : notebook.id,
                                )
                              }
                            >
                              <svg
                                className="h-5 w-5"
                                viewBox="0 0 24 24"
                                fill="currentColor"
                                aria-hidden="true"
                              >
                                <circle cx="12" cy="5" r="1.7" />
                                <circle cx="12" cy="12" r="1.7" />
                                <circle cx="12" cy="19" r="1.7" />
                              </svg>
                            </button>

                            {menuId === notebook.id && (
                              <div
                                className="menu-pop absolute top-full right-0 z-30 mt-1 flex min-w-48 flex-col overflow-hidden rounded-xl border border-line-strong/40 bg-elevated p-1 shadow-lg backdrop-blur-md"
                                role="menu"
                              >
                                {effectiveScope === 'trash' ? (
                                  <>
                                    <button
                                      className="btn btn--text w-full justify-start"
                                      type="button"
                                      role="menuitem"
                                      disabled={busyId !== null}
                                      onClick={() =>
                                        runAction(notebook.id, () =>
                                          notebookApi.restore(notebook.id),
                                        )
                                      }
                                    >
                                      {t('notebooks.restore')}
                                    </button>
                                    <button
                                      className="btn btn--text w-full justify-start text-error"
                                      type="button"
                                      role="menuitem"
                                      disabled={busyId !== null}
                                      onClick={() => {
                                        setMenuId(null);
                                        setConfirmingId(notebook.id);
                                      }}
                                    >
                                      {t('notebooks.delete')}
                                    </button>
                                  </>
                                ) : (
                                  <>
                                    <button
                                      className="btn btn--text w-full justify-start"
                                      type="button"
                                      role="menuitem"
                                      disabled={busyId !== null}
                                      onClick={() => openEdit(notebook)}
                                    >
                                      {t('notebooks.edit')}
                                    </button>
                                    {effectiveScope === 'mine' && (
                                      <>
                                        <button
                                          className="btn btn--text w-full justify-start"
                                          type="button"
                                          role="menuitem"
                                          disabled={busyId !== null}
                                          onClick={() => openPanel(notebook, 'slug')}
                                        >
                                          {t('notebooks.changeSlug')}
                                        </button>
                                        <button
                                          className="btn btn--text w-full justify-start"
                                          type="button"
                                          role="menuitem"
                                          disabled={busyId !== null}
                                          onClick={() => openPanel(notebook, 'share')}
                                        >
                                          {t('notebooks.sharing')}
                                        </button>
                                        <button
                                          className="btn btn--text w-full justify-start"
                                          type="button"
                                          role="menuitem"
                                          disabled={busyId !== null}
                                          onClick={() => openPanel(notebook, 'code')}
                                        >
                                          {t('notebooks.accessCode')}
                                        </button>
                                        <button
                                          className="btn btn--text w-full justify-start"
                                          type="button"
                                          role="menuitem"
                                          disabled={busyId !== null}
                                          onClick={() =>
                                            runAction(notebook.id, () =>
                                              notebookApi.changeVisibility(
                                                notebook.id,
                                                notebook.visibility === 'public'
                                                  ? 'private'
                                                  : 'public',
                                              ),
                                            )
                                          }
                                        >
                                          {t(
                                            notebook.visibility === 'public'
                                              ? 'notebooks.makePrivate'
                                              : 'notebooks.makePublic',
                                          )}
                                        </button>
                                        <button
                                          className="btn btn--text w-full justify-start"
                                          type="button"
                                          role="menuitem"
                                          disabled={busyId !== null}
                                          onClick={() =>
                                            runAction(notebook.id, () =>
                                              notebookApi.trash(notebook.id),
                                            )
                                          }
                                        >
                                          {t('notebooks.trash')}
                                        </button>
                                      </>
                                    )}
                                  </>
                                )}
                              </div>
                            )}
                          </div>
                        )}
                      </div>

                      <p
                        className={`line-clamp-3 text-sm wrap-break-word ${
                          notebook.description ? 'text-ink' : 'italic text-muted'
                        }`}
                      >
                        {notebook.description ?? t('notebooks.noDescription')}
                      </p>

                      <footer className="mt-auto flex flex-wrap items-center justify-between gap-x-3 gap-y-1 border-t border-ink/6 pt-2.5 text-xs text-muted">
                        {(effectiveScope === 'public' || effectiveScope === 'shared') && (
                          <span className="truncate">
                            {t('notebooks.by', { name: notebook.ownerDisplayName })}
                          </span>
                        )}
                        <span>
                          {t('notebooks.updated', { date: formatDate(notebook.updatedAtUtc) })}
                        </span>
                      </footer>

                      {effectiveScope === 'trash' && confirmingId === notebook.id && (
                        <div className="flex flex-wrap items-center gap-1 border-t border-line-strong/30 pt-2">
                          <span className="px-2.5 text-sm text-error">
                            {t('notebooks.confirmDelete')}
                          </span>
                          <button
                            className="btn btn--filled"
                            type="button"
                            disabled={busyId !== null}
                            onClick={() =>
                              runAction(notebook.id, () => notebookApi.delete(notebook.id))
                            }
                          >
                            {t('notebooks.confirm')}
                          </button>
                          <button
                            className="btn btn--text"
                            type="button"
                            onClick={() => setConfirmingId(null)}
                          >
                            {t('notebooks.cancel')}
                          </button>
                        </div>
                      )}
                    </article>
                  </li>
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
