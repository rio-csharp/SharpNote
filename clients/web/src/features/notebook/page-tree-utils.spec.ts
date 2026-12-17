import type { PageTreeNode } from '@core/pages/page-api';
import {
  computeDropToRootPayload,
  computeMovePayload,
  findFirstDocument,
  findNodeById,
  findNodeBySlug,
  findPathById,
  flattenDocuments,
  getSubtreeHeight,
  isDescendant,
  MAX_PAGE_DEPTH,
} from './page-tree-utils';

function node(
  id: string,
  parentId: string | null = null,
  children: PageTreeNode[] = [],
): PageTreeNode {
  return {
    id,
    parentId,
    kind: children.length > 0 ? 'folder' : 'document',
    title: `Page ${id}`,
    slug: `page-${id}`,
    sortKey: id,
    isArchived: false,
    children,
  };
}

describe('page-tree-utils', () => {
  const tree: PageTreeNode[] = [
    node('a', null, [node('a1', 'a'), node('a2', 'a', [node('a2x', 'a2')])]),
    node('b', null),
    node('c', null),
  ];

  it('finds nodes by id, slug, and builds ancestor paths', () => {
    expect(findNodeById(tree, 'a2x')?.slug).toBe('page-a2x');
    expect(findNodeBySlug(tree, 'page-a1')?.id).toBe('a1');
    expect(findPathById(tree, 'a2x').map((item) => item.id)).toEqual(['a', 'a2', 'a2x']);
    expect(isDescendant(tree, 'a', 'a2x')).toBe(true);
    expect(isDescendant(tree, 'b', 'a2x')).toBe(false);
    expect(getSubtreeHeight(tree[0]!)).toBe(3);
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

  it('rejects drops that would exceed max nesting depth', () => {
    let deep: PageTreeNode = node(`d${MAX_PAGE_DEPTH}`, `d${MAX_PAGE_DEPTH - 1}`);
    for (let level = MAX_PAGE_DEPTH - 1; level >= 1; level -= 1) {
      deep = node(`d${level}`, level === 1 ? null : `d${level - 1}`, [deep]);
    }
    const forest = [deep, node('extra', null)];

    expect(computeMovePayload(forest, 'extra', `d${MAX_PAGE_DEPTH}`, 'inside')).toBeNull();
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

  it('flattens documents in depth-first order and skips folders and archived items by default', () => {
    const withArchived: PageTreeNode[] = [
      { ...node('arch', null), isArchived: true },
      ...tree,
    ];
    expect(flattenDocuments(withArchived).map((item) => item.id)).toEqual([
      'a1',
      'a2x',
      'b',
      'c',
    ]);
    expect(flattenDocuments(withArchived, { includeArchived: true }).map((item) => item.id)).toEqual(
      ['arch', 'a1', 'a2x', 'b', 'c'],
    );
    expect(findFirstDocument(withArchived)?.id).toBe('a1');
    expect(findFirstDocument(withArchived, { includeArchived: true })?.id).toBe('arch');
  });
});
