import type { PageTreeNode } from '@core/pages/page-api';
import {
  canMoveInto,
  computeDropToRootPayload,
  computeDropToRootPayloadFromFacts,
  computeMovePayload,
  computeMovePayloadFromFacts,
  computeMoveToParentPayload,
  countDescendants,
  createMoveFacts,
  getMoveDestinations,
  filterPageTree,
  findFallbackAfterTrash,
  findFirstPage,
  findNodeById,
  findNodeBySlug,
  findPathById,
  flattenPages,
  getSubtreeHeight,
  isDescendant,
  MAX_PAGE_DEPTH,
  moveTreeNodeOptimistically,
  patchTreeNode,
} from './page-tree-utils';

function node(
  id: string,
  parentId: string | null = null,
  children: PageTreeNode[] = [],
  icon: string | null = null,
): PageTreeNode {
  return {
    id,
    parentId,
    title: `Page ${id}`,
    icon,
    slug: `page-${id}`,
    children,
  };
}

describe('page-tree-utils', () => {
  const tree: PageTreeNode[] = [
    node('a', null, [node('a1', 'a'), node('a2', 'a', [node('a2x', 'a2')])]),
    node('b', null),
    node('c', null),
  ];

  it('finds nodes by id, slug, counts descendants, and builds ancestor paths', () => {
    expect(findNodeById(tree, 'a2x')?.slug).toBe('page-a2x');
    expect(findNodeBySlug(tree, 'page-a1')?.id).toBe('a1');
    expect(findPathById(tree, 'a2x').map((item) => item.id)).toEqual(['a', 'a2', 'a2x']);
    expect(isDescendant(tree, 'a', 'a2x')).toBe(true);
    expect(isDescendant(tree, 'b', 'a2x')).toBe(false);
    expect(getSubtreeHeight(tree[0]!)).toBe(3);
    expect(countDescendants(tree[0]!)).toBe(3);
    expect(countDescendants(tree[1]!)).toBe(0);
  });

  it('computes before, after, and inside move payloads', () => {
    expect(computeMovePayload(tree, 'c', 'a', 'before')).toEqual({
      parentId: null,
      afterPageId: null,
    });
    expect(computeMovePayload(tree, 'c', 'a', 'after')).toEqual({
      parentId: null,
      afterPageId: 'a',
    });
    expect(computeMovePayload(tree, 'b', 'a', 'inside')).toEqual({
      parentId: 'a',
      afterPageId: 'a2',
    });
  });

  it('rejects self-drops, cycle drops, and no-op drops', () => {
    expect(computeMovePayload(tree, 'a', 'a', 'inside')).toBeNull();
    expect(computeMovePayload(tree, 'a', 'a2x', 'inside')).toBeNull();
    expect(computeMovePayload(tree, 'a', 'a2x', 'before')).toBeNull();
    expect(computeMovePayload(tree, 'b', 'a', 'after')).toBeNull();
    expect(computeMovePayload(tree, 'a2', 'a', 'inside')).toBeNull();
  });

  it('rejects moves that would exceed max nesting depth', () => {
    let deep: PageTreeNode = node(`d${MAX_PAGE_DEPTH}`, `d${MAX_PAGE_DEPTH - 1}`);
    for (let level = MAX_PAGE_DEPTH - 1; level >= 1; level -= 1) {
      deep = node(`d${level}`, level === 1 ? null : `d${level - 1}`, [deep]);
    }
    const forest = [deep, node('extra', null)];

    expect(computeMovePayload(forest, 'extra', `d${MAX_PAGE_DEPTH}`, 'inside')).toBeNull();
    expect(canMoveInto(forest, 'extra', `d${MAX_PAGE_DEPTH}`)).toBe(false);
    expect(canMoveInto(forest, 'extra', `d${MAX_PAGE_DEPTH - 1}`)).toBe(true);
    expect(computeMovePayload(forest, 'extra', `d${MAX_PAGE_DEPTH - 1}`, 'inside')).toEqual({
      parentId: `d${MAX_PAGE_DEPTH - 1}`,
      afterPageId: `d${MAX_PAGE_DEPTH}`,
    });
  });

  it('computes drop-to-root payload and ignores already-last root item', () => {
    expect(computeDropToRootPayload(tree, 'a1')).toEqual({
      parentId: null,
      afterPageId: 'c',
    });
    expect(computeDropToRootPayload(tree, 'c')).toBeNull();
  });

  it('plans destinations in one linear walk with depth and cycle guards', () => {
    const plan = getMoveDestinations(tree, 'a2x');
    expect(plan.canAppendToRoot).toBe(true);
    expect(plan.destinations.map((destination) => destination.id)).toEqual([
      'a',
      'a1',
      'a2',
      'b',
      'c',
    ]);
    expect(plan.destinations.find((destination) => destination.id === 'a2')?.disabled).toBe(true);

    const a1Plan = getMoveDestinations(tree, 'a1');
    expect(a1Plan.canAppendToRoot).toBe(true);
    expect(a1Plan.destinations.map((destination) => destination.id)).toEqual([
      'a',
      'a2',
      'a2x',
      'b',
      'c',
    ]);
    expect(a1Plan.destinations.find((destination) => destination.id === 'a')?.disabled).toBe(false);

    const a2Plan = getMoveDestinations(tree, 'a2');
    expect(a2Plan.canAppendToRoot).toBe(true);
    expect(a2Plan.destinations.map((destination) => destination.id)).toEqual(['a', 'a1', 'b', 'c']);
    expect(a2Plan.destinations.find((destination) => destination.id === 'a')?.disabled).toBe(true);
    expect(a2Plan.destinations.find((destination) => destination.id === 'a1')?.depth).toBe(1);

    const lastRootPlan = getMoveDestinations(tree, 'c');
    expect(lastRootPlan.canAppendToRoot).toBe(false);

    expect(getMoveDestinations(tree, 'missing')).toEqual({
      destinations: [],
      canAppendToRoot: false,
    });
  });

  it('keeps same-parent appends and rejects already-last child no-ops', () => {
    expect(computeMoveToParentPayload(tree, 'a1', 'a')).toEqual({
      parentId: 'a',
      afterPageId: 'a2',
    });
    expect(computeMoveToParentPayload(tree, 'a2', 'a')).toBeNull();
    expect(computeMoveToParentPayload(tree, 'b', 'a')).toEqual({
      parentId: 'a',
      afterPageId: 'a2',
    });
    expect(computeMoveToParentPayload(tree, 'b', 'a2x')).toEqual({
      parentId: 'a2x',
      afterPageId: null,
    });
    expect(computeMoveToParentPayload(tree, 'a', 'a2x')).toBeNull();
    expect(computeMoveToParentPayload(tree, 'a', 'a')).toBeNull();
    expect(computeMoveToParentPayload(tree, 'a', null)).toEqual({
      parentId: null,
      afterPageId: 'c',
    });
    expect(computeMoveToParentPayload(tree, 'c', null)).toBeNull();

    const lastChildPlan = getMoveDestinations(tree, 'a2');
    expect(lastChildPlan.destinations.some((destination) => destination.id === 'a2x')).toBe(false);
    expect(computeMoveToParentPayload(tree, 'a2', 'a1')).toEqual({
      parentId: 'a1',
      afterPageId: null,
    });
  });

  it('reuses move facts across repeated drag checks without changing results', () => {
    const facts = createMoveFacts(tree, 'a2', 2);
    expect(facts).not.toBeNull();
    if (!facts) {
      return;
    }

    expect(computeMovePayloadFromFacts(facts, 'b', 'before')).toEqual({
      parentId: null,
      afterPageId: 'a',
    });
    expect(computeMovePayloadFromFacts(facts, 'b', 'inside')).toEqual({
      parentId: 'b',
      afterPageId: null,
    });
    expect(computeMovePayloadFromFacts(facts, 'a2x', 'inside')).toBeNull();
    expect(computeMovePayloadFromFacts(facts, 'a2', 'after')).toBeNull();
    expect(computeDropToRootPayloadFromFacts(facts)).toEqual({
      parentId: null,
      afterPageId: 'c',
    });

    const rootFacts = createMoveFacts(tree, 'c');
    expect(rootFacts).not.toBeNull();
    if (!rootFacts) {
      return;
    }
    expect(computeDropToRootPayloadFromFacts(rootFacts)).toBeNull();
    expect(computeMovePayloadFromFacts(rootFacts, 'a', 'before')).toEqual({
      parentId: null,
      afterPageId: null,
    });
    expect(computeMovePayloadFromFacts(rootFacts, 'a', 'after')).toEqual({
      parentId: null,
      afterPageId: 'a',
    });
  });

  it('rejects cycle drops and depth overflow in the destination plan', () => {
    let deep: PageTreeNode = node(`d${MAX_PAGE_DEPTH}`, `d${MAX_PAGE_DEPTH - 1}`);
    for (let level = MAX_PAGE_DEPTH - 1; level >= 1; level -= 1) {
      deep = node(`d${level}`, level === 1 ? null : `d${level - 1}`, [deep]);
    }
    const forest = [deep, node('extra', null)];

    expect(getMoveDestinations(forest, 'd1')).toEqual({
      destinations: [],
      canAppendToRoot: true,
    });
    expect(getMoveDestinations(forest, 'extra').destinations.map((item) => item.id)).toEqual([
      'd1',
      'd2',
      'd3',
      'd4',
      'd5',
      'd6',
      'd7',
      'd8',
      'd9',
    ]);
    expect(canMoveInto(forest, 'extra', 'd10')).toBe(false);
    expect(canMoveInto(forest, 'extra', 'd9')).toBe(true);
    expect(computeMoveToParentPayload(forest, 'extra', 'd10')).toBeNull();
    expect(computeMoveToParentPayload(forest, 'extra', 'd9')).toEqual({
      parentId: 'd9',
      afterPageId: 'd10',
    });
  });

  it('traverses full pre-order including parent nodes (A -> B -> C -> D -> E -> F)', () => {
    const specTree: PageTreeNode[] = [
      node('A', null, [node('B', 'A', [node('C', 'B'), node('D', 'B')]), node('E', 'A')]),
      node('F', null),
    ];
    expect(flattenPages(specTree).map((item) => item.id)).toEqual(['A', 'B', 'C', 'D', 'E', 'F']);
    expect(findFirstPage(specTree)?.id).toBe('A');
  });

  it('finds fallback page after trashing a branch or the last branch', () => {
    expect(findFallbackAfterTrash(tree, 'a')?.id).toBe('b');
    expect(findFallbackAfterTrash(tree, 'c')?.id).toBe('b');
    expect(findFallbackAfterTrash([node('only', null)], 'only')).toBeNull();
  });

  it('patches and optimistically moves nodes without mutating unrelated fields', () => {
    const moved = moveTreeNodeOptimistically(tree, 'c', {
      parentId: 'a',
      afterPageId: null,
    });
    expect(moved[0]?.children.map((child) => child.id)).toEqual(['c', 'a1', 'a2']);
    expect(moved.map((root) => root.id)).toEqual(['a', 'b']);

    const patched = patchTreeNode(moved, 'c', (item) => ({ ...item, title: 'Renamed C' }));
    expect(findNodeById(patched, 'c')?.title).toBe('Renamed C');
    expect(filterPageTree(patched, 'renamed')[0]?.children[0]?.id).toBe('c');
  });
});
