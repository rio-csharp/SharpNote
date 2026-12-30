import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState, type ChangeEvent, type FormEvent, type RefObject } from 'react';
import { useSearchParams } from 'react-router';
import { useAuth } from '@core/auth/auth-store';
import {
  notebookApi,
  type NotebookScope,
  type NotebookSummary,
} from '@core/notebooks/notebook-api';
import { evictNotebookCaches as evictNotebookPageCaches } from '@core/query/notebook-cache';

const PAGE_SIZE = 12;
const SEARCH_DELAY_MS = 300;
const VALID_SCOPES: ReadonlySet<NotebookScope> = new Set(['mine', 'shared', 'public', 'trash']);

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

export interface UseHomeNotebooksOptions {
  searchInputRef: RefObject<HTMLInputElement | null>;
  onResetTransientUi: () => void;
  onDeleted: () => void;
}

export function useHomeNotebooks({
  searchInputRef,
  onResetTransientUi,
  onDeleted,
}: UseHomeNotebooksOptions) {
  const { isAuthenticated: signedIn, user } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();
  const queryClient = useQueryClient();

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

  const [nowMs, setNowMs] = useState(() => Date.now());
  useEffect(() => {
    const timer = window.setInterval(() => setNowMs(Date.now()), 60_000);
    return () => window.clearInterval(timer);
  }, []);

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
  }, [
    notebooksQuery.data,
    notebooksQuery.isPlaceholderData,
    page,
    effectiveScope,
    appliedQuery,
    defaultTab,
    setSearchParams,
  ]);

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
      onDeleted();
      evictNotebookCaches(notebook);
      await invalidateNotebooks();
    },
  });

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
    onResetTransientUi();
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

  function runAction(id: string, run: () => Promise<unknown>, evict?: NotebookSummary): void {
    if (busyId !== null) {
      return;
    }

    setBusyId(id);
    setActionError(null);
    actionMutation.mutate({ id, run, evict });
  }

  function resetSearchInput(): void {
    cancelSearchTimer();
    setQueryInput('');
  }

  const result = notebooksQuery.data ?? null;
  const loading = notebooksQuery.isFetching;

  return {
    signedIn,
    effectiveScope,
    appliedQuery,
    queryInput,
    page,
    nowMs,
    result,
    items: result?.items ?? [],
    totalPages: result?.totalPages ?? 0,
    loading,
    isRefreshing: refreshing || loading,
    isPlaceholderData: notebooksQuery.isPlaceholderData,
    loadError: notebooksQuery.isError ? notebooksQuery.error : null,
    actionError,
    busyId,
    saveMutation,
    deleteMutation,
    refetch: () => void notebooksQuery.refetch(),
    invalidateNotebooks,
    handleSearchInput,
    clearSearch,
    handleSearchSubmit,
    selectScope,
    goToPage,
    handleRefresh,
    runAction,
    resetSearchInput,
  };
}
