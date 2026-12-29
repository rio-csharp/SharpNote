import { useMutation, useQueryClient } from '@tanstack/react-query';
import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router';
import {
  pageApi,
  type MovePageRequest,
  type PageDetail,
  type PageTreeNode,
} from '@core/pages/page-api';
import { clearNotebookPageCache } from '@core/pages/page-cache';
import { recordFrequentEmoji } from '@core/ui/frequent-emojis';
import {
  findFallbackAfterTrash,
  findNodeById,
  findNodeBySlug,
  getCurrentPlacement,
  moveTreeNodeOptimistically,
  patchTreeNode,
} from './page-tree-utils';

export interface UsePageMutationsOptions {
  notebookId: string | null;
  treeQueryKey: readonly unknown[];
  baseUrl: string;
  pageSlug: string | null;
  activePage: PageDetail | null;
  tree: readonly PageTreeNode[];
  editorDirty: boolean;
  onPendingNavHref: (href: string) => void;
  onExpandParent: (parentId: string) => void;
  onCloseSlugDialog: () => void;
  onCloseMoveDialog: () => void;
  onCloseTrashConfirm: () => void;
  onRenamingPage: (state: { id: string; from: string; to: string }) => void;
  onActionError: (error: unknown) => void;
}

type PatchableField = 'title' | 'icon';

function useOptimisticFieldMutation<K extends PatchableField>({
  field,
  request,
  notebookId,
  treeQueryKey,
  tree,
  contextKeyRef,
  mountedRef,
  patchPageInCache,
  invalidateSearchAndNotebooks,
  onActionError,
}: {
  field: K;
  request: (pageId: string, value: PageTreeNode[K]) => Promise<PageDetail>;
  notebookId: string | null;
  treeQueryKey: readonly unknown[];
  tree: readonly PageTreeNode[];
  contextKeyRef: React.RefObject<string>;
  mountedRef: React.RefObject<boolean>;
  patchPageInCache: (
    targetTreeKey: readonly unknown[],
    targetNotebookId: string | null,
    pageId: string,
    treePatch: (node: PageTreeNode) => PageTreeNode,
    detailPatch: (detail: PageDetail) => PageDetail,
  ) => void;
  invalidateSearchAndNotebooks: (targetNotebookId: string | null) => void;
  onActionError: (error: unknown) => void;
}) {
  return useMutation({
    mutationFn: (payload: { pageId: string; value: PageTreeNode[K] }) => {
      const expectedContext = contextKeyRef.current;
      const targetTreeKey = treeQueryKey;
      const targetNotebookId = notebookId;
      return request(payload.pageId, payload.value).then((updated) => ({
        updated,
        expectedContext,
        targetTreeKey,
        targetNotebookId,
      }));
    },
    onMutate: (payload) => {
      onActionError(null);
      const expectedContext = contextKeyRef.current;
      const targetTreeKey = treeQueryKey;
      const targetNotebookId = notebookId;
      const previousValue = (findNodeById(tree, payload.pageId)?.[field] ?? null) as PageTreeNode[K];

      patchPageInCache(
        targetTreeKey,
        targetNotebookId,
        payload.pageId,
        (node) => ({ ...node, [field]: payload.value }),
        (detail) => ({ ...detail, [field]: payload.value }),
      );
      return {
        expectedContext,
        targetTreeKey,
        targetNotebookId,
        previousValue,
        optimisticValue: payload.value,
      };
    },
    onSuccess: ({ updated, expectedContext, targetTreeKey, targetNotebookId }) => {
      if (!mountedRef.current || contextKeyRef.current !== expectedContext) {
        return;
      }
      patchPageInCache(
        targetTreeKey,
        targetNotebookId,
        updated.id,
        (node) => ({ ...node, [field]: updated[field] }),
        (detail) => ({ ...detail, [field]: updated[field], updatedAtUtc: updated.updatedAtUtc }),
      );
      invalidateSearchAndNotebooks(targetNotebookId);
    },
    onError: (error, variables, context) => {
      if (!context || !mountedRef.current || contextKeyRef.current !== context.expectedContext) {
        return;
      }
      patchPageInCache(
        context.targetTreeKey,
        context.targetNotebookId,
        variables.pageId,
        (node) =>
          node[field] === context.optimisticValue
            ? { ...node, [field]: context.previousValue }
            : node,
        (detail) =>
          detail[field] === context.optimisticValue
            ? { ...detail, [field]: context.previousValue }
            : detail,
      );
      onActionError(error);
    },
  });
}

export function usePageMutations({
  notebookId,
  treeQueryKey,
  baseUrl,
  pageSlug,
  activePage,
  tree,
  editorDirty,
  onPendingNavHref,
  onExpandParent,
  onCloseSlugDialog,
  onCloseMoveDialog,
  onCloseTrashConfirm,
  onRenamingPage,
  onActionError,
}: UsePageMutationsOptions) {
  const queryClient = useQueryClient();
  const navigate = useNavigate();

  const contextKey = JSON.stringify(treeQueryKey);
  const contextKeyRef = useRef(contextKey);
  const mountedRef = useRef(true);
  const currentSlug = useRef(pageSlug);
  useEffect(() => {
    currentSlug.current = pageSlug;
  }, [pageSlug]);
  const moveInFlightRef = useRef(false);
  const [movePending, setMovePending] = useState(false);

  useEffect(() => {
    contextKeyRef.current = contextKey;
  }, [contextKey]);

  useEffect(() => {
    mountedRef.current = true;
    return () => {
      mountedRef.current = false;
    };
  }, []);

  function isSameContext(expected: string): boolean {
    return mountedRef.current && contextKeyRef.current === expected;
  }

  function invalidateSearchAndNotebooks(targetNotebookId: string | null): void {
    if (targetNotebookId) {
      void queryClient.invalidateQueries({ queryKey: ['notes-search', targetNotebookId] });
    }
    void queryClient.invalidateQueries({ queryKey: ['notes-search', null] });
    void queryClient.invalidateQueries({ queryKey: ['notebooks'] });
  }

  function patchPageInCache(
    targetTreeKey: readonly unknown[],
    targetNotebookId: string | null,
    pageId: string,
    treePatch: (node: PageTreeNode) => PageTreeNode,
    detailPatch: (detail: PageDetail) => PageDetail,
  ): void {
    void queryClient.cancelQueries({ queryKey: targetTreeKey, exact: true });
    if (targetNotebookId) {
      void queryClient.cancelQueries({ queryKey: ['pages', targetNotebookId, 'by-id', pageId] });
    }
    queryClient.setQueryData<PageTreeNode[]>(targetTreeKey, (current) =>
      current ? patchTreeNode(current, pageId, treePatch) : current,
    );
    if (targetNotebookId) {
      queryClient.setQueriesData<PageDetail>(
        { queryKey: ['pages', targetNotebookId, 'by-id', pageId] },
        (current) => (current ? detailPatch(current) : current),
      );
    }
  }

  const sharedFieldArgs = {
    notebookId,
    treeQueryKey,
    tree,
    contextKeyRef,
    mountedRef,
    patchPageInCache,
    invalidateSearchAndNotebooks,
    onActionError,
  };

  const renameMutation = useOptimisticFieldMutation({
    ...sharedFieldArgs,
    field: 'title',
    request: (pageId, title) => pageApi.changeTitle(pageId, title),
  });

  const iconMutation = useOptimisticFieldMutation({
    ...sharedFieldArgs,
    field: 'icon',
    request: async (pageId, icon) => {
      const updated = await pageApi.changeIcon(pageId, icon);
      if (updated.icon) {
        recordFrequentEmoji(updated.icon);
      }
      return updated;
    },
  });

  const createMutation = useMutation({
    mutationFn: (payload: {
      title: string;
      parentId: string | null;
      icon?: string | null;
      slug?: string | null;
    }) => {
      const targetNotebookId = notebookId!;
      const expectedContext = contextKeyRef.current;
      return pageApi
        .create(targetNotebookId, {
          title: payload.title,
          parentId: payload.parentId,
          icon: payload.icon ?? null,
          slug: payload.slug ?? null,
        })
        .then((created) => ({ created, expectedContext, targetNotebookId }));
    },
    onMutate: () => onActionError(null),
    onSuccess: ({ created, expectedContext, targetNotebookId }) => {
      if (!isSameContext(expectedContext)) {
        return;
      }
      if (created.parentId) {
        onExpandParent(created.parentId);
      }
      void queryClient.invalidateQueries({ queryKey: ['pages', targetNotebookId, 'tree'] });
      invalidateSearchAndNotebooks(targetNotebookId);

      const target = `${baseUrl}/${encodeURIComponent(created.slug)}`;
      if (editorDirty) {
        onPendingNavHref(target);
      } else {
        void navigate(target);
      }
    },
    onError: (error) => {
      if (mountedRef.current) {
        onActionError(error);
      }
    },
  });

  const slugMutation = useMutation({
    mutationFn: (payload: { pageId: string; slug: string }) => {
      const expectedContext = contextKeyRef.current;
      const targetNotebookId = notebookId;
      const targetTreeKey = treeQueryKey;
      return pageApi.changeSlug(payload.pageId, payload.slug).then((updated) => ({
        updated,
        expectedContext,
        targetNotebookId,
        targetTreeKey,
      }));
    },
    onSuccess: ({ updated, expectedContext, targetNotebookId, targetTreeKey }) => {
      if (!isSameContext(expectedContext)) {
        return;
      }
      const wasActive = activePage?.id === updated.id;
      onCloseSlugDialog();
      onActionError(null);
      patchPageInCache(
        targetTreeKey,
        targetNotebookId,
        updated.id,
        (node) => ({ ...node, slug: updated.slug }),
        (detail) => ({ ...detail, slug: updated.slug, updatedAtUtc: updated.updatedAtUtc }),
      );
      invalidateSearchAndNotebooks(targetNotebookId);
      if (wasActive && pageSlug) {
        onRenamingPage({ id: updated.id, from: pageSlug, to: updated.slug });
        void navigate(`${baseUrl}/${encodeURIComponent(updated.slug)}`, { replace: true });
      }
    },
  });

  function movePage(pageId: string, move: MovePageRequest): void {
    if (moveInFlightRef.current || !notebookId) {
      return;
    }

    const expectedContext = contextKeyRef.current;
    const targetTreeKey = treeQueryKey;
    const previousPlacement = getCurrentPlacement(tree, pageId);
    if (!previousPlacement) {
      return;
    }

    void queryClient.cancelQueries({ queryKey: targetTreeKey, exact: true });
    moveInFlightRef.current = true;
    setMovePending(true);
    onActionError(null);
    if (move.parentId) {
      onExpandParent(move.parentId);
    }

    queryClient.setQueryData<PageTreeNode[]>(targetTreeKey, (current) =>
      current ? moveTreeNodeOptimistically(current, pageId, move) : current,
    );

    void pageApi
      .move(pageId, move)
      .then((moved) => {
        if (!isSameContext(expectedContext)) {
          return;
        }
        onCloseMoveDialog();
        queryClient.setQueryData<PageTreeNode[]>(targetTreeKey, (current) =>
          current
            ? patchTreeNode(current, moved.id, (node) => ({ ...node, parentId: moved.parentId }))
            : current,
        );
        void queryClient.invalidateQueries({ queryKey: targetTreeKey });
      })
      .catch((error) => {
        if (!isSameContext(expectedContext)) {
          return;
        }
        queryClient.setQueryData<PageTreeNode[]>(targetTreeKey, (current) =>
          current ? moveTreeNodeOptimistically(current, pageId, previousPlacement) : current,
        );
        onActionError(error);
        void queryClient.invalidateQueries({ queryKey: targetTreeKey });
      })
      .finally(() => {
        moveInFlightRef.current = false;
        if (mountedRef.current) {
          setMovePending(false);
        }
      });
  }

  const trashMutation = useMutation({
    mutationFn: (pageId: string) => {
      const expectedContext = contextKeyRef.current;
      return pageApi.trash(pageId).then(() => ({
        expectedContext,
        targetNotebookId: notebookId,
        pageId,
      }));
    },
    onMutate: () => onActionError(null),
    onSuccess: ({ expectedContext, targetNotebookId, pageId }) => {
      if (!isSameContext(expectedContext)) {
        return;
      }
      onCloseTrashConfirm();
      if (targetNotebookId) {
        void clearNotebookPageCache(targetNotebookId);
        void queryClient.invalidateQueries({ queryKey: ['pages', targetNotebookId, 'tree'] });
        void queryClient.invalidateQueries({ queryKey: ['pages', targetNotebookId, 'trash'] });
        invalidateSearchAndNotebooks(targetNotebookId);
      }
      const removed = findNodeById(tree, pageId);
      const slug = currentSlug.current;
      if (removed && slug && findNodeBySlug([removed], slug)) {
        const fallback = findFallbackAfterTrash(tree, pageId);
        const nextUrl = fallback ? `${baseUrl}/${encodeURIComponent(fallback.slug)}` : baseUrl;
        void navigate(nextUrl, { replace: true });
      }
    },
    onError: (error) => {
      if (mountedRef.current) {
        onCloseTrashConfirm();
        onActionError(error);
      }
    },
  });

  return {
    createMutation,
    renameMutation,
    iconMutation,
    slugMutation,
    trashMutation,
    movePage,
    movePending,
    mutationPending:
      createMutation.isPending ||
      renameMutation.isPending ||
      iconMutation.isPending ||
      slugMutation.isPending ||
      trashMutation.isPending ||
      movePending,
  };
}
