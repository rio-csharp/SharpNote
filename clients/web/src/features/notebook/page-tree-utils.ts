import type { MovePageRequest, PageTreeNode } from '@core/pages/page-api';

export const MAX_PAGE_DEPTH = 10;

export type DropPosition = 'before' | 'inside' | 'after';

export function findNodeById(nodes: readonly PageTreeNode[], id: string): PageTreeNode | null {
  for (const node of nodes) {
    if (node.id === id) {
      return node;
    }
    const found = findNodeById(node.children, id);
    if (found) {
      return found;
    }
  }
  return null;
}

export function findNodeBySlug(nodes: readonly PageTreeNode[], slug: string): PageTreeNode | null {
  for (const node of nodes) {
    if (node.slug === slug) {
      return node;
    }
    const found = findNodeBySlug(node.children, slug);
    if (found) {
      return found;
    }
  }
  return null;
}

export function findPathById(nodes: readonly PageTreeNode[], id: string): PageTreeNode[] {
  for (const node of nodes) {
    if (node.id === id) {
      return [node];
    }
    const childPath = findPathById(node.children, id);
    if (childPath.length > 0) {
      return [node, ...childPath];
    }
  }
  return [];
}

export function isDescendant(
  nodes: readonly PageTreeNode[],
  ancestorId: string,
  candidateId: string,
): boolean {
  const ancestor = findNodeById(nodes, ancestorId);
  if (!ancestor) {
    return false;
  }
  return findNodeById(ancestor.children, candidateId) !== null;
}

export function getSubtreeHeight(node: PageTreeNode): number {
  if (node.children.length === 0) {
    return 1;
  }
  let maxChild = 0;
  for (const child of node.children) {
    const height = getSubtreeHeight(child);
    if (height > maxChild) {
      maxChild = height;
    }
  }
  return 1 + maxChild;
}

export function getNodeDepth(nodes: readonly PageTreeNode[], id: string): number {
  return findPathById(nodes, id).length;
}

function getSiblings(nodes: readonly PageTreeNode[], parentId: string | null): readonly PageTreeNode[] {
  if (parentId === null) {
    return nodes;
  }
  return findNodeById(nodes, parentId)?.children ?? [];
}

export function computeMovePayload(
  nodes: readonly PageTreeNode[],
  draggedId: string,
  targetId: string,
  position: DropPosition,
): MovePageRequest | null {
  if (draggedId === targetId) {
    return null;
  }

  const dragged = findNodeById(nodes, draggedId);
  const target = findNodeById(nodes, targetId);
  if (!dragged || !target) {
    return null;
  }

  if (isDescendant(nodes, draggedId, targetId)) {
    return null;
  }

  const draggedHeight = getSubtreeHeight(dragged);

  if (position === 'inside') {
    const targetDepth = getNodeDepth(nodes, targetId);
    if (targetDepth + draggedHeight > MAX_PAGE_DEPTH) {
      return null;
    }

    const children = target.children.filter((child) => child.id !== draggedId);
    const lastChild = children[children.length - 1];
    const afterPageId = lastChild ? lastChild.id : null;

    if (dragged.parentId === targetId && target.children[target.children.length - 1]?.id === draggedId) {
      return null;
    }

    return { parentId: targetId, afterPageId };
  }

  const newParentId = target.parentId;
  const parentDepth = newParentId === null ? 0 : getNodeDepth(nodes, newParentId);
  if (parentDepth + draggedHeight > MAX_PAGE_DEPTH) {
    return null;
  }

  const siblings = getSiblings(nodes, newParentId);
  const remaining = siblings.filter((sibling) => sibling.id !== draggedId);
  const targetIndex = remaining.findIndex((sibling) => sibling.id === targetId);
  if (targetIndex === -1) {
    return null;
  }

  const afterPageId =
    position === 'before'
      ? (remaining[targetIndex - 1]?.id ?? null)
      : (remaining[targetIndex]?.id ?? null);

  if (dragged.parentId === newParentId) {
    const currentIndex = siblings.findIndex((sibling) => sibling.id === draggedId);
    const currentAfterId = currentIndex > 0 ? (siblings[currentIndex - 1]?.id ?? null) : null;
    if (currentAfterId === afterPageId) {
      return null;
    }
  }

  return { parentId: newParentId, afterPageId };
}

export function computeDropToRootPayload(
  nodes: readonly PageTreeNode[],
  draggedId: string,
): MovePageRequest | null {
  const dragged = findNodeById(nodes, draggedId);
  if (!dragged) {
    return null;
  }

  const remaining = nodes.filter((node) => node.id !== draggedId);
  const afterPageId = remaining[remaining.length - 1]?.id ?? null;

  if (dragged.parentId === null && nodes[nodes.length - 1]?.id === draggedId) {
    return null;
  }

  return { parentId: null, afterPageId };
}

export function filterPageTree(
  nodes: readonly PageTreeNode[],
  options: { search: string; showArchived: boolean },
): PageTreeNode[] {
  const query = options.search.trim().toLowerCase();

  function walk(list: readonly PageTreeNode[]): PageTreeNode[] {
    const result: PageTreeNode[] = [];
    for (const node of list) {
      if (!options.showArchived && node.isArchived) {
        continue;
      }

      const filteredChildren = walk(node.children);
      const matchesSelf =
        query.length === 0 ||
        node.title.toLowerCase().includes(query) ||
        node.slug.toLowerCase().includes(query);

      if (matchesSelf || filteredChildren.length > 0) {
        result.push({
          ...node,
          children: filteredChildren,
        });
      }
    }
    return result;
  }

  return walk(nodes);
}

export function collectParentIds(nodes: readonly PageTreeNode[]): Set<string> {
  const ids = new Set<string>();
  function walk(list: readonly PageTreeNode[]): void {
    for (const node of list) {
      if (node.children.length > 0) {
        ids.add(node.id);
        walk(node.children);
      }
    }
  }
  walk(nodes);
  return ids;
}

export function flattenDocuments(
  nodes: readonly PageTreeNode[],
  options: { includeArchived?: boolean } = {},
): PageTreeNode[] {
  const includeArchived = options.includeArchived ?? false;
  const result: PageTreeNode[] = [];
  function walk(list: readonly PageTreeNode[]): void {
    for (const node of list) {
      if (!includeArchived && node.isArchived) {
        continue;
      }
      if (node.kind === 'document') {
        result.push(node);
      }
      if (node.children.length > 0) {
        walk(node.children);
      }
    }
  }
  walk(nodes);
  return result;
}

export function findFirstDocument(
  nodes: readonly PageTreeNode[],
  options: { includeArchived?: boolean } = {},
): PageTreeNode | null {
  const includeArchived = options.includeArchived ?? false;
  for (const node of nodes) {
    if (!includeArchived && node.isArchived) {
      continue;
    }
    if (node.kind === 'document') {
      return node;
    }
    const found = findFirstDocument(node.children, options);
    if (found) {
      return found;
    }
  }
  return null;
}
