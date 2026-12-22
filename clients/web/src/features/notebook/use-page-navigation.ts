import { useEffect, useMemo, useState } from 'react';
import { useNavigate } from 'react-router';
import type { PageTreeNode } from '@core/pages/page-api';
import {
  findFirstPage,
  findNodeBySlug,
  findPathById,
  flattenPages,
} from './page-tree-utils';

export interface UsePageNavigationOptions {
  tree: readonly PageTreeNode[];
  treeSuccess: boolean;
  treeFetching: boolean;
  pageSlug: string | null;
  baseUrl: string;
}

export function usePageNavigation({
  tree,
  treeSuccess,
  treeFetching,
  pageSlug,
  baseUrl,
}: UsePageNavigationOptions) {
  const navigate = useNavigate();

  const activeTreeNode = useMemo(
    () => (pageSlug ? findNodeBySlug(tree, pageSlug) : null),
    [tree, pageSlug],
  );

  const [renamingPage, setRenamingPage] = useState<{
    id: string;
    from: string;
    to: string;
  } | null>(null);

  if (
    renamingPage &&
    ((pageSlug !== renamingPage.from && pageSlug !== renamingPage.to) ||
      (pageSlug === renamingPage.to && activeTreeNode?.id === renamingPage.id))
  ) {
    setRenamingPage(null);
  }

  const pageId = activeTreeNode?.id ?? renamingPage?.id ?? null;

  useEffect(() => {
    if (pageSlug !== null || !treeSuccess || treeFetching) {
      return;
    }
    const target = findFirstPage(tree);
    if (target) {
      void navigate(`${baseUrl}/${encodeURIComponent(target.slug)}`, { replace: true });
    }
  }, [pageSlug, treeSuccess, treeFetching, tree, baseUrl, navigate]);

  const orderedPages = useMemo(() => flattenPages(tree), [tree]);

  const { prevPage, nextPage } = useMemo(() => {
    if (!pageId) {
      return { prevPage: null, nextPage: null };
    }
    const index = orderedPages.findIndex((item) => item.id === pageId);
    if (index === -1) {
      return { prevPage: null, nextPage: null };
    }
    return {
      prevPage: index > 0 ? orderedPages[index - 1]! : null,
      nextPage: index < orderedPages.length - 1 ? orderedPages[index + 1]! : null,
    };
  }, [pageId, orderedPages]);

  const breadcrumbs = useMemo(
    () => (pageId ? findPathById(tree, pageId) : []),
    [tree, pageId],
  );

  return {
    activeTreeNode,
    pageId,
    orderedPages,
    prevPage,
    nextPage,
    breadcrumbs,
    setRenamingPage,
  };
}
