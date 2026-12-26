import type { QueryClient } from '@tanstack/react-query';
import { HttpError } from '@core/http/http-error';
import { clearNotebookPageCache, deleteCachedPage } from '@core/pages/page-cache';

export const pageKeys = {
  all: (notebookId: string) => ['pages', notebookId] as const,
  tree: (notebookId: string | null, userId: string | null, codeEpoch: number) =>
    ['pages', notebookId, 'tree', userId, codeEpoch] as const,
  treePrefix: (notebookId: string) => ['pages', notebookId, 'tree'] as const,
  detail: (
    notebookId: string | null,
    pageId: string | null,
    userId: string | null,
    codeEpoch: number,
  ) => ['pages', notebookId, 'by-id', pageId, userId, codeEpoch] as const,
  detailByPage: (notebookId: string, pageId: string) =>
    ['pages', notebookId, 'by-id', pageId] as const,
  detailPrefix: (notebookId: string) => ['pages', notebookId, 'by-id'] as const,
  blocks: (notebookId: string, pageId: string, codeEpoch: number) =>
    ['pages', notebookId, 'blocks', pageId, codeEpoch] as const,
  blocksByPage: (notebookId: string, pageId: string) =>
    ['pages', notebookId, 'blocks', pageId] as const,
  blocksPrefix: (notebookId: string) => ['pages', notebookId, 'blocks'] as const,
  trashPrefix: (notebookId: string) => ['pages', notebookId, 'trash'] as const,
};

const revokedAccessKeys = new Set<string>();

export function markAccessRevoked(contextKey: string): void {
  revokedAccessKeys.add(contextKey);
}

export function clearAccessRevoked(contextKey: string): void {
  revokedAccessKeys.delete(contextKey);
}

export function isAccessRevoked(contextKey: string): boolean {
  return revokedAccessKeys.has(contextKey);
}

export function resetRevokedAccessForTest(): void {
  revokedAccessKeys.clear();
}

export function isAccessRejectionError(error: unknown): boolean {
  return (
    error instanceof HttpError &&
    (error.status === 401 || error.status === 403 || error.status === 404)
  );
}

export function evictNotebookCaches(queryClient: QueryClient, notebookId: string): void {
  void clearNotebookPageCache(notebookId);
  queryClient.removeQueries({ queryKey: pageKeys.all(notebookId) });
  queryClient.removeQueries({ queryKey: ['notes-search', notebookId] });
}

export function invalidatePageContentUpdated(
  queryClient: QueryClient,
  notebookId: string,
  pageId: string | null,
  userId?: string | null,
): void {
  if (pageId) {
    void deleteCachedPage(userId, notebookId, pageId);
  }
  void queryClient.invalidateQueries({ queryKey: pageKeys.treePrefix(notebookId) });
  if (pageId) {
    void queryClient.invalidateQueries({ queryKey: pageKeys.detailByPage(notebookId, pageId) });
  }
  void queryClient.invalidateQueries({ queryKey: ['notes-search', notebookId] });
  void queryClient.invalidateQueries({ queryKey: ['notes-search', null] });
}

export function invalidateAiWorkspaceMutated(
  queryClient: QueryClient,
  notebookId: string | null,
  notebookQueryKey: readonly unknown[],
): void {
  if (notebookId) {
    void clearNotebookPageCache(notebookId);
    void queryClient.invalidateQueries({ queryKey: pageKeys.treePrefix(notebookId) });
    void queryClient.invalidateQueries({ queryKey: pageKeys.detailPrefix(notebookId) });
    void queryClient.invalidateQueries({ queryKey: pageKeys.blocksPrefix(notebookId) });
    void queryClient.invalidateQueries({ queryKey: pageKeys.trashPrefix(notebookId) });
    void queryClient.invalidateQueries({ queryKey: ['notes-search', notebookId] });
  }
  void queryClient.invalidateQueries({ queryKey: notebookQueryKey });
  void queryClient.invalidateQueries({ queryKey: ['notebooks'] });
  void queryClient.invalidateQueries({ queryKey: ['notes-search', null] });
}
