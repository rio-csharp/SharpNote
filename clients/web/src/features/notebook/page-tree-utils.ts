import type { MovePageRequest, PageTreeNode } from '@core/pages/page-api';

export const MAX_PAGE_DEPTH = 10;
export const TREE_INDENT_PX = 14;
export const TREE_ROW_BASE_PADDING_PX = 6;
export const TREE_GUIDE_BASE_OFFSET_PX = 16;

export type DropPosition = 'before' | 'inside' | 'after';

function findNode(
  nodes: readonly PageTreeNode[],
  predicate: (node: PageTreeNode) => boolean,
): PageTreeNode | null {
  for (const node of nodes) {
    if (predicate(node)) {
      return node;
    }
    const found = findNode(node.children, predicate);
    if (found) {
      return found;
    }
  }
  return null;
}

export function findNodeById(nodes: readonly PageTreeNode[], id: string): PageTreeNode | null {
  return findNode(nodes, (node) => node.id === id);
}

export function findNodeBySlug(nodes: readonly PageTreeNode[], slug: string): PageTreeNode | null {
  return findNode(nodes, (node) => node.slug === slug);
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

export function countDescendants(node: PageTreeNode): number {
  let count = 0;
  for (const child of node.children) {
    count += 1 + countDescendants(child);
  }
  return count;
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

function getSiblings(
  nodes: readonly PageTreeNode[],
  parentId: string | null,
): readonly PageTreeNode[] {
  if (parentId === null) {
    return nodes;
  }
  return findNodeById(nodes, parentId)?.children ?? [];
}

export function getCurrentPlacement(
  nodes: readonly PageTreeNode[],
  pageId: string,
): MovePageRequest | null {
  const node = findNodeById(nodes, pageId);
  if (!node) {
    return null;
  }
  const siblings = getSiblings(nodes, node.parentId);
  const index = siblings.findIndex((sibling) => sibling.id === pageId);
  return {
    parentId: node.parentId,
    afterPageId: index > 0 ? (siblings[index - 1]?.id ?? null) : null,
  };
}

export interface MoveTreeEntry {
  node: PageTreeNode;
  parentId: string | null;
  siblings: readonly PageTreeNode[];
  index: number;
  depth: number;
  order: number;
  subtreeEnd: number;
}

export interface MoveTreeFacts {
  tree: readonly PageTreeNode[];
  source: MoveTreeEntry;
  sourceHeight: number;
  sourceIsLastChild: boolean;
  rootAppendAfterId: string | null;
  rootAppendPossible: boolean;
  byId: ReadonlyMap<string, MoveTreeEntry>;
}

export function createMoveFacts(
  nodes: readonly PageTreeNode[],
  sourceId: string,
  precomputedHeight?: number,
): MoveTreeFacts | null {
  const byId = new Map<string, MoveTreeEntry>();
  let order = 0;

  function walk(list: readonly PageTreeNode[], parentId: string | null, depth: number): void {
    for (let index = 0; index < list.length; index += 1) {
      const node = list[index]!;
      const entry: MoveTreeEntry = {
        node,
        parentId,
        siblings: list,
        index,
        depth,
        order,
        subtreeEnd: order,
      };
      order += 1;
      byId.set(node.id, entry);
      if (node.children.length > 0) {
        walk(node.children, node.id, depth + 1);
      }
      entry.subtreeEnd = order - 1;
    }
  }

  walk(nodes, null, 1);
  const source = byId.get(sourceId);
  if (!source) {
    return null;
  }
  const sourceHeight = precomputedHeight ?? getSubtreeHeight(source.node);
  const sourceIsLastChild = source.index === source.siblings.length - 1;
  const sourceIsRoot = source.parentId === null;
  const rootAppendPossible = !(sourceIsRoot && sourceIsLastChild);
  const rootAppendAfterId =
    sourceIsRoot && sourceIsLastChild
      ? (nodes[nodes.length - 2]?.id ?? null)
      : (nodes[nodes.length - 1]?.id ?? null);

  return {
    tree: nodes,
    source,
    sourceHeight,
    sourceIsLastChild,
    rootAppendAfterId,
    rootAppendPossible,
    byId,
  };
}

export interface MoveDestination {
  id: string;
  title: string;
  slug: string;
  icon: string | null;
  depth: number;
  disabled: boolean;
}

export interface MoveDestinationPlan {
  destinations: MoveDestination[];
  canAppendToRoot: boolean;
}

export function getMoveDestinations(
  nodes: readonly PageTreeNode[],
  sourceId: string,
  sourceHeight?: number,
): MoveDestinationPlan {
  let subtreeHeight = sourceHeight;
  if (subtreeHeight === undefined) {
    const source = findNodeById(nodes, sourceId);
    if (!source) {
      return { destinations: [], canAppendToRoot: false };
    }
    subtreeHeight = getSubtreeHeight(source);
  }
  const height = subtreeHeight;

  const destinations: MoveDestination[] = [];
  const sourceState: {
    found: boolean;
    parentId: string | null;
    parentDestination: MoveDestination | null;
    isLastChild: boolean;
  } = {
    found: false,
    parentId: null,
    parentDestination: null,
    isLastChild: false,
  };

  function walk(
    list: readonly PageTreeNode[],
    depth: number,
    parentId: string | null,
    parentDestination: MoveDestination | null,
  ): void {
    for (let index = 0; index < list.length; index += 1) {
      const node = list[index]!;
      if (node.id === sourceId) {
        sourceState.found = true;
        sourceState.parentId = parentId;
        sourceState.parentDestination = parentDestination;
        sourceState.isLastChild = index === list.length - 1;
        continue;
      }
      if (depth + 1 + height > MAX_PAGE_DEPTH) {
        continue;
      }
      const destination: MoveDestination = {
        id: node.id,
        title: node.title,
        slug: node.slug,
        icon: node.icon,
        depth,
        disabled: false,
      };
      destinations.push(destination);
      if (node.children.length > 0) {
        walk(node.children, depth + 1, node.id, destination);
      }
    }
  }

  walk(nodes, 0, null, null);
  if (!sourceState.found) {
    return { destinations: [], canAppendToRoot: false };
  }

  if (sourceState.isLastChild && sourceState.parentDestination) {
    sourceState.parentDestination.disabled = true;
  }

  return {
    destinations,
    canAppendToRoot: !(sourceState.parentId === null && sourceState.isLastChild),
  };
}

export function canMoveInto(
  nodes: readonly PageTreeNode[],
  sourceId: string,
  targetParentId: string | null,
  sourceHeight?: number,
): boolean {
  const facts = createMoveFacts(nodes, sourceId, sourceHeight);
  if (!facts) {
    return false;
  }
  if (targetParentId === sourceId) {
    return false;
  }
  if (targetParentId === null) {
    return facts.sourceHeight <= MAX_PAGE_DEPTH;
  }
  const target = facts.byId.get(targetParentId);
  if (!target) {
    return false;
  }
  if (target.order > facts.source.order && target.order <= facts.source.subtreeEnd) {
    return false;
  }
  return target.depth + facts.sourceHeight <= MAX_PAGE_DEPTH;
}

export function computeMovePayloadFromFacts(
  facts: MoveTreeFacts,
  targetId: string,
  position: DropPosition,
): MovePageRequest | null {
  const { source } = facts;
  if (source.node.id === targetId) {
    return null;
  }
  const target = facts.byId.get(targetId);
  if (!target) {
    return null;
  }
  if (target.order > source.order && target.order <= source.subtreeEnd) {
    return null;
  }

  if (position === 'inside') {
    if (target.depth + facts.sourceHeight > MAX_PAGE_DEPTH) {
      return null;
    }
    const lastChild = target.node.children[target.node.children.length - 1];
    if (lastChild?.id === source.node.id) {
      return null;
    }
    return { parentId: targetId, afterPageId: lastChild?.id ?? null };
  }

  const newParentId = target.parentId;
  const parentDepth = newParentId === null ? 0 : (facts.byId.get(newParentId)?.depth ?? 0);
  if (parentDepth + facts.sourceHeight > MAX_PAGE_DEPTH) {
    return null;
  }

  const siblings = target.siblings;
  let afterPageId: string | null;
  if (position === 'after') {
    afterPageId = targetId;
  } else if (source.parentId === newParentId) {
    if (target.index === 0) {
      afterPageId = null;
    } else if (target.index - 1 === source.index) {
      afterPageId = siblings[target.index - 2]?.id ?? null;
    } else {
      afterPageId = siblings[target.index - 1]?.id ?? null;
    }
  } else {
    afterPageId = siblings[target.index - 1]?.id ?? null;
  }

  if (source.parentId === newParentId) {
    const currentAfterId = source.index > 0 ? (siblings[source.index - 1]?.id ?? null) : null;
    if (currentAfterId === afterPageId) {
      return null;
    }
  }

  return { parentId: newParentId, afterPageId };
}

export function computeMovePayload(
  nodes: readonly PageTreeNode[],
  draggedId: string,
  targetId: string,
  position: DropPosition,
  precomputedDraggedHeight?: number,
): MovePageRequest | null {
  const facts = createMoveFacts(nodes, draggedId, precomputedDraggedHeight);
  if (!facts) {
    return null;
  }
  return computeMovePayloadFromFacts(facts, targetId, position);
}

export function computeDropToRootPayloadFromFacts(facts: MoveTreeFacts): MovePageRequest | null {
  if (!facts.rootAppendPossible) {
    return null;
  }
  return { parentId: null, afterPageId: facts.rootAppendAfterId };
}

export function computeDropToRootPayload(
  nodes: readonly PageTreeNode[],
  draggedId: string,
): MovePageRequest | null {
  const facts = createMoveFacts(nodes, draggedId);
  if (!facts) {
    return null;
  }
  return computeDropToRootPayloadFromFacts(facts);
}

export function computeMoveToParentPayload(
  nodes: readonly PageTreeNode[],
  sourceId: string,
  targetParentId: string | null,
): MovePageRequest | null {
  const facts = createMoveFacts(nodes, sourceId);
  if (!facts) {
    return null;
  }
  if (targetParentId === sourceId) {
    return null;
  }

  let parentDepth = 0;
  let siblings: readonly PageTreeNode[] = nodes;
  if (targetParentId !== null) {
    const targetParent = facts.byId.get(targetParentId);
    if (!targetParent) {
      return null;
    }
    if (targetParent.order > facts.source.order && targetParent.order <= facts.source.subtreeEnd) {
      return null;
    }
    parentDepth = targetParent.depth;
    siblings = targetParent.node.children;
  }
  if (parentDepth + facts.sourceHeight > MAX_PAGE_DEPTH) {
    return null;
  }

  let afterPageId: string | null = null;
  for (let index = siblings.length - 1; index >= 0; index -= 1) {
    const sibling = siblings[index]!;
    if (sibling.id !== sourceId) {
      afterPageId = sibling.id;
      break;
    }
  }

  const currentAfterId =
    facts.source.index > 0 ? (facts.source.siblings[facts.source.index - 1]?.id ?? null) : null;
  if (facts.source.parentId === targetParentId && currentAfterId === afterPageId) {
    return null;
  }
  return { parentId: targetParentId, afterPageId };
}

export function patchTreeNode(
  nodes: readonly PageTreeNode[],
  pageId: string,
  updater: (node: PageTreeNode) => PageTreeNode,
): PageTreeNode[] {
  let changed = false;
  const next = nodes.map((node) => {
    if (node.id === pageId) {
      changed = true;
      return updater(node);
    }
    if (node.children.length > 0) {
      const updatedChildren = patchTreeNode(node.children, pageId, updater);
      if (updatedChildren !== node.children) {
        changed = true;
        return { ...node, children: updatedChildren };
      }
    }
    return node;
  });
  return changed ? next : (nodes as PageTreeNode[]);
}

export function moveTreeNodeOptimistically(
  nodes: readonly PageTreeNode[],
  pageId: string,
  placement: MovePageRequest,
): PageTreeNode[] {
  let extracted: PageTreeNode | null = null;

  function remove(list: readonly PageTreeNode[]): PageTreeNode[] {
    const result: PageTreeNode[] = [];
    for (const node of list) {
      if (node.id === pageId) {
        extracted = { ...node, parentId: placement.parentId };
        continue;
      }
      if (node.children.length > 0) {
        result.push({ ...node, children: remove(node.children) });
      } else {
        result.push(node);
      }
    }
    return result;
  }

  const withoutSource = remove(nodes);
  if (!extracted) {
    return nodes as PageTreeNode[];
  }
  const movedNode: PageTreeNode = extracted;

  function insertIntoList(list: readonly PageTreeNode[]): PageTreeNode[] {
    const next = [...list];
    if (placement.afterPageId === null) {
      next.unshift(movedNode);
      return next;
    }
    const index = next.findIndex((item) => item.id === placement.afterPageId);
    if (index === -1) {
      next.push(movedNode);
    } else {
      next.splice(index + 1, 0, movedNode);
    }
    return next;
  }

  if (placement.parentId === null) {
    return insertIntoList(withoutSource);
  }

  function insertUnderParent(list: readonly PageTreeNode[]): PageTreeNode[] {
    return list.map((node) => {
      if (node.id === placement.parentId) {
        return { ...node, children: insertIntoList(node.children) };
      }
      if (node.children.length > 0) {
        return { ...node, children: insertUnderParent(node.children) };
      }
      return node;
    });
  }

  return insertUnderParent(withoutSource);
}

export function filterPageTree(nodes: readonly PageTreeNode[], search: string): PageTreeNode[] {
  const query = search.trim().toLowerCase();
  if (!query) {
    return nodes as PageTreeNode[];
  }

  function walk(list: readonly PageTreeNode[]): PageTreeNode[] {
    const result: PageTreeNode[] = [];
    for (const node of list) {
      const filteredChildren = walk(node.children);
      const matchesSelf =
        node.title.toLowerCase().includes(query) || node.slug.toLowerCase().includes(query);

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

export function flattenPages(nodes: readonly PageTreeNode[]): PageTreeNode[] {
  const result: PageTreeNode[] = [];
  function walk(list: readonly PageTreeNode[]): void {
    for (const node of list) {
      result.push(node);
      if (node.children.length > 0) {
        walk(node.children);
      }
    }
  }
  walk(nodes);
  return result;
}

export function findFirstPage(nodes: readonly PageTreeNode[]): PageTreeNode | null {
  return nodes[0] ?? null;
}

export function findFallbackAfterTrash(
  nodes: readonly PageTreeNode[],
  trashedId: string,
): PageTreeNode | null {
  const ordered = flattenPages(nodes);
  const trashedNode = findNodeById(nodes, trashedId);
  if (!trashedNode) {
    return ordered[0] ?? null;
  }

  const removedIds = new Set<string>(flattenPages([trashedNode]).map((item) => item.id));
  const startIndex = ordered.findIndex((item) => item.id === trashedId);
  if (startIndex === -1) {
    return ordered.find((item) => !removedIds.has(item.id)) ?? null;
  }

  for (let i = startIndex + 1; i < ordered.length; i += 1) {
    if (!removedIds.has(ordered[i]!.id)) {
      return ordered[i]!;
    }
  }

  for (let i = startIndex - 1; i >= 0; i -= 1) {
    if (!removedIds.has(ordered[i]!.id)) {
      return ordered[i]!;
    }
  }

  return null;
}
