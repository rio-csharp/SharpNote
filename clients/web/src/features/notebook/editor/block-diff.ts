import {
  CONTAINER_BLOCK_TYPES,
  type BlockContent,
  type BlockOpRequest,
  type BlockResponse,
} from '@core/blocks/block-api';
import { createTempBlockId, isGuid, type LocalBlock } from './block-adapter';

function canonicalizeValue(value: unknown): unknown {
  if (Array.isArray(value)) {
    return value.map(canonicalizeValue);
  }
  if (value !== null && typeof value === 'object') {
    const entries = Object.entries(value as Record<string, unknown>)
      .filter(([k, v]) => {
        if (v === undefined || v === null) return false;
        if (k === 'marks' && Array.isArray(v) && v.length === 0) return false;
        return true;
      })
      .sort(([a], [b]) => (a < b ? -1 : a > b ? 1 : 0));
    const normalized: Record<string, unknown> = {};
    for (const [k, v] of entries) {
      normalized[k] = canonicalizeValue(v);
    }
    return normalized;
  }
  return value;
}

function contentsEqual(a: BlockContent, b: BlockContent): boolean {
  return JSON.stringify(canonicalizeValue(a)) === JSON.stringify(canonicalizeValue(b));
}

function isSingleEmptyParagraph(blocks: readonly LocalBlock[]): boolean {
  if (blocks.length !== 1) return false;
  const only = blocks[0];
  if (only?.type !== 'paragraph' || only.parentId !== null) return false;
  const spans = (only.content as { spans?: readonly { text: string }[] }).spans;
  return !spans || spans.length === 0 || spans.every((s) => s.text.length === 0);
}

export function diffBlocksToOps(
  baseline: readonly BlockResponse[],
  current: readonly LocalBlock[],
): BlockOpRequest[] {
  const effectiveCurrent = isSingleEmptyParagraph(current) ? [] : current;
  if (baseline.length === 0 && effectiveCurrent.length === 0) {
    return [];
  }

  const baselineById = new Map<string, BlockResponse>();
  for (const block of baseline) {
    baselineById.set(block.id, block);
  }

  const effectiveIdMap = new Map<string, string>();
  const usedTempIds = new Set<string>();

  for (const block of effectiveCurrent) {
    if (baselineById.has(block.id)) {
      effectiveIdMap.set(block.id, block.id);
    } else {
      let tempId = !isGuid(block.id) && block.id.trim().length > 0 ? block.id : createTempBlockId();
      while (usedTempIds.has(tempId) || baselineById.has(tempId) || isGuid(tempId)) {
        tempId = createTempBlockId();
      }
      usedTempIds.add(tempId);
      effectiveIdMap.set(block.id, tempId);
    }
  }

  const normalizedCurrent: LocalBlock[] = effectiveCurrent.map((block) => ({
    id: effectiveIdMap.get(block.id)!,
    parentId: block.parentId !== null ? (effectiveIdMap.get(block.parentId) ?? null) : null,
    type: block.type,
    content: block.content,
  }));

  const survivingIds = new Set<string>();
  for (const block of normalizedCurrent) {
    if (baselineById.has(block.id)) {
      survivingIds.add(block.id);
    }
  }

  const deletedIds = new Set<string>();
  for (const block of baseline) {
    if (!survivingIds.has(block.id)) {
      deletedIds.add(block.id);
    }
  }

  const serverChildren = new Map<string | null, string[]>();
  const serverParent = new Map<string, string | null>();
  const grouped = new Map<string | null, BlockResponse[]>();

  for (const block of baseline) {
    const parent =
      block.parentBlockId !== null && baselineById.has(block.parentBlockId)
        ? block.parentBlockId
        : null;
    serverParent.set(block.id, parent);
    const list = grouped.get(parent);
    if (list) {
      list.push(block);
    } else {
      grouped.set(parent, [block]);
    }
  }

  for (const [parentId, list] of grouped.entries()) {
    serverChildren.set(
      parentId,
      list.map((b) => b.id),
    );
  }

  const ops: BlockOpRequest[] = [];
  const deferredLeafTypeUpdates: LocalBlock[] = [];
  const expectedVersions = new Map<string, number>();
  for (const block of baseline) {
    expectedVersions.set(block.id, block.version);
  }

  for (const block of normalizedCurrent) {
    const base = baselineById.get(block.id);
    if (!base) {
      continue;
    }

    const typeChanged = base.type !== block.type;
    const contentChanged = !contentsEqual(base.content, block.content);
    if (!typeChanged && !contentChanged) {
      continue;
    }

    const containerToLeaf =
      typeChanged && CONTAINER_BLOCK_TYPES.has(base.type) && !CONTAINER_BLOCK_TYPES.has(block.type);
    if (containerToLeaf) {
      deferredLeafTypeUpdates.push(block);
      continue;
    }

    ops.push({
      op: 'update',
      blockId: block.id,
      ...(typeChanged ? { type: block.type } : {}),
      content: block.content,
      baseVersion: base.version,
    });
    expectedVersions.set(block.id, base.version + 1);
  }

  const lastEmittedChildByParent = new Map<string | null, string | null>();

  for (const block of normalizedCurrent) {
    const targetParentId = block.parentId;
    const prevSiblingId = lastEmittedChildByParent.get(targetParentId) ?? null;
    lastEmittedChildByParent.set(targetParentId, block.id);

    const isNew = !baselineById.has(block.id);

    if (isNew) {
      ops.push({
        op: 'insert',
        tempId: block.id,
        type: block.type,
        parentBlockId: targetParentId,
        afterBlockId: prevSiblingId,
        content: block.content,
      });

      const siblings = serverChildren.get(targetParentId) ?? [];
      if (prevSiblingId === null) {
        siblings.unshift(block.id);
      } else {
        const idx = siblings.indexOf(prevSiblingId);
        siblings.splice(idx >= 0 ? idx + 1 : siblings.length, 0, block.id);
      }
      serverChildren.set(targetParentId, siblings);
      serverParent.set(block.id, targetParentId);
      continue;
    }

    const currentParentId = serverParent.get(block.id) ?? null;
    const currentSiblings = (serverChildren.get(targetParentId) ?? []).filter(
      (id) => !deletedIds.has(id),
    );
    const currentIndex = currentSiblings.indexOf(block.id);
    const expectedPrev = currentIndex > 0 ? currentSiblings[currentIndex - 1] : null;

    if (currentParentId === targetParentId && currentIndex >= 0 && expectedPrev === prevSiblingId) {
      continue;
    }

    const moveBaseVersion = expectedVersions.get(block.id) ?? baselineById.get(block.id)?.version ?? 1;
    ops.push({
      op: 'move',
      blockId: block.id,
      parentBlockId: targetParentId,
      afterBlockId: prevSiblingId,
      baseVersion: moveBaseVersion,
    });
    expectedVersions.set(block.id, moveBaseVersion + 1);

    const oldSiblings = serverChildren.get(currentParentId);
    if (oldSiblings) {
      const oldIdx = oldSiblings.indexOf(block.id);
      if (oldIdx >= 0) {
        oldSiblings.splice(oldIdx, 1);
      }
    }

    const targetSiblings = serverChildren.get(targetParentId) ?? [];
    if (prevSiblingId === null) {
      targetSiblings.unshift(block.id);
    } else {
      const idx = targetSiblings.indexOf(prevSiblingId);
      targetSiblings.splice(idx >= 0 ? idx + 1 : targetSiblings.length, 0, block.id);
    }
    serverChildren.set(targetParentId, targetSiblings);
    serverParent.set(block.id, targetParentId);
  }

  for (const block of baseline) {
    if (!deletedIds.has(block.id)) {
      continue;
    }
    const parentDeleted = block.parentBlockId !== null && deletedIds.has(block.parentBlockId);
    if (parentDeleted) {
      continue;
    }
    ops.push({
      op: 'delete',
      blockId: block.id,
      baseVersion: block.version,
    });
  }

  for (const block of deferredLeafTypeUpdates) {
    const base = baselineById.get(block.id)!;
    ops.push({
      op: 'update',
      blockId: block.id,
      type: block.type,
      content: block.content,
      baseVersion: expectedVersions.get(block.id) ?? base.version,
    });
  }

  return ops;
}

export function hasBlockChanges(
  baseline: readonly BlockResponse[],
  current: readonly LocalBlock[],
): boolean {
  return diffBlocksToOps(baseline, current).length > 0;
}
