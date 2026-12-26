import { useQueryClient, type QueryClient, type QueryKey } from '@tanstack/react-query';
import { useEffect, type RefObject } from 'react';
import { blockApi } from '@core/blocks/block-api';
import { pageApi, type PageTreeNode } from '@core/pages/page-api';
import { getCachedPage, putCachedPage } from '@core/pages/page-cache';
import { pageKeys } from '@core/query/notebook-cache';

const PREFETCH_DELAY_MS = 5000;
const PREFETCH_AHEAD = 2;
const PREFETCH_BEHIND = 1;
const PREFETCH_MEMORY_FRESH_MS = 60 * 1000;
const PREFETCH_IDB_FRESH_MS = 5 * 60 * 1000;

function canHydrateQuery(queryClient: QueryClient, key: QueryKey): boolean {
  const state = queryClient.getQueryState(key);
  if (!state) return true;
  return state.status === 'pending' && state.data === undefined;
}

export function computePrefetchPageIds(
  orderedPages: readonly PageTreeNode[],
  activePageId: string | null,
  ahead = PREFETCH_AHEAD,
  behind = PREFETCH_BEHIND,
): string[] {
  if (orderedPages.length === 0) return [];
  if (activePageId === null) {
    return orderedPages.slice(0, 2).map((p) => p.id);
  }
  const activeIndex = orderedPages.findIndex((p) => p.id === activePageId);
  if (activeIndex === -1) {
    return orderedPages.slice(0, 2).map((p) => p.id);
  }

  const ids: string[] = [];
  const maxOffset = Math.max(ahead, behind);
  for (let offset = 1; offset <= maxOffset; offset++) {
    if (offset <= ahead) {
      const next = orderedPages[activeIndex + offset];
      if (next) ids.push(next.id);
    }
    if (offset <= behind) {
      const prev = orderedPages[activeIndex - offset];
      if (prev) ids.push(prev.id);
    }
  }
  return ids;
}

export interface UsePagePrefetchOptions {
  notebookId: string | null;
  userId: string | null;
  accessCodeRef: RefObject<string | null>;
  codeEpoch: number;
  orderedPages: readonly PageTreeNode[];
  activePageId: string | null;
  isEditing: boolean;
}

export function usePagePrefetch({
  notebookId,
  userId,
  accessCodeRef,
  codeEpoch,
  orderedPages,
  activePageId,
  isEditing,
}: UsePagePrefetchOptions): void {
  const queryClient = useQueryClient();

  useEffect(() => {
    if (!notebookId || !activePageId || accessCodeRef.current !== null) return;
    const pageKey = pageKeys.detail(notebookId, activePageId, userId, codeEpoch);
    const blocksKey = pageKeys.blocks(notebookId, activePageId, codeEpoch);
    if (!canHydrateQuery(queryClient, pageKey) && !canHydrateQuery(queryClient, blocksKey)) {
      return;
    }

    let cancelled = false;
    void getCachedPage(userId, notebookId, activePageId).then((entry) => {
      if (cancelled || !entry) return;
      if (canHydrateQuery(queryClient, pageKey)) {
        queryClient.setQueryData(pageKey, entry.page, { updatedAt: entry.cachedAt });
      }
      if (canHydrateQuery(queryClient, blocksKey)) {
        queryClient.setQueryData(blocksKey, entry.blocks, { updatedAt: entry.cachedAt });
      }
    });

    return () => {
      cancelled = true;
    };
  }, [notebookId, activePageId, userId, codeEpoch, accessCodeRef, queryClient]);

  useEffect(() => {
    if (!notebookId || orderedPages.length === 0 || isEditing) return;

    const targetIds = computePrefetchPageIds(orderedPages, activePageId);
    if (targetIds.length === 0) return;

    let cancelled = false;
    let activeFetchKey: QueryKey | null = null;

    const timer = window.setTimeout(() => {
      const runSerial = async () => {
        for (const targetId of targetIds) {
          if (cancelled) return;
          const pageKey = pageKeys.detail(notebookId, targetId, userId, codeEpoch);
          const blocksKey = pageKeys.blocks(notebookId, targetId, codeEpoch);
          const persistToIdb = accessCodeRef.current === null;

          const now = Date.now();
          const pageState = queryClient.getQueryState(pageKey);
          const blocksState = queryClient.getQueryState(blocksKey);
          const memoryFresh =
            Boolean(pageState?.data) &&
            Boolean(blocksState?.data) &&
            !pageState?.isInvalidated &&
            !blocksState?.isInvalidated &&
            now - (pageState?.dataUpdatedAt ?? 0) < PREFETCH_MEMORY_FRESH_MS &&
            now - (blocksState?.dataUpdatedAt ?? 0) < PREFETCH_MEMORY_FRESH_MS;
          if (memoryFresh) continue;

          if (persistToIdb) {
            const cached = await getCachedPage(userId, notebookId, targetId);
            if (cancelled) return;
            if (cached) {
              if (canHydrateQuery(queryClient, pageKey)) {
                queryClient.setQueryData(pageKey, cached.page, { updatedAt: cached.cachedAt });
              }
              if (canHydrateQuery(queryClient, blocksKey)) {
                queryClient.setQueryData(blocksKey, cached.blocks, { updatedAt: cached.cachedAt });
              }
              if (Date.now() - cached.cachedAt < PREFETCH_IDB_FRESH_MS) {
                continue;
              }
            }
          }

          try {
            activeFetchKey = pageKey;
            const page = await queryClient.fetchQuery({
              queryKey: pageKey,
              queryFn: ({ signal }) => pageApi.get(targetId, accessCodeRef.current, signal),
              staleTime: PREFETCH_MEMORY_FRESH_MS,
            });
            activeFetchKey = null;
            if (cancelled) return;

            activeFetchKey = blocksKey;
            const blocks = await queryClient.fetchQuery({
              queryKey: blocksKey,
              queryFn: ({ signal }) => blockApi.list(targetId, accessCodeRef.current, signal),
              staleTime: PREFETCH_MEMORY_FRESH_MS,
            });
            activeFetchKey = null;
            if (cancelled) return;

            if (persistToIdb) {
              await putCachedPage(userId, notebookId, page, blocks);
            }
          } catch {
            activeFetchKey = null;
            // Ignore aborted or transient prefetch failures
          }
        }
      };

      void runSerial();
    }, PREFETCH_DELAY_MS);

    return () => {
      cancelled = true;
      window.clearTimeout(timer);
      if (activeFetchKey) {
        const keyToCancel = activeFetchKey;
        const observers =
          queryClient.getQueryCache().find({ queryKey: keyToCancel })?.getObserversCount() ?? 0;
        if (observers === 0) {
          void queryClient.cancelQueries({ queryKey: keyToCancel, exact: true });
        }
      }
    };
  }, [notebookId, userId, accessCodeRef, codeEpoch, orderedPages, activePageId, isEditing, queryClient]);
}
