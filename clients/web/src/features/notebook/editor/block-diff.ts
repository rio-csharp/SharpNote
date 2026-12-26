import type { BlockVersionExpectation } from '@core/api';
import {
  CONTAINER_BLOCK_TYPES,
  type BlockContent,
  type BlockOpRequest,
  type BlockResponse,
} from '@core/blocks/block-api';
import { createTempBlockId, isGuid, type LocalBlock } from './block-adapter';

export class MaxBlockDepthError extends Error {
  constructor() {
    super('Blocks cannot be nested more than 10 levels deep.');
    this.name = 'MaxBlockDepthError';
  }
}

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
  const clientInsertIdByTempId = new Map<string, string>();
  const usedClientInsertIds = new Set<string>();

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
      if (isGuid(block.id) && !usedClientInsertIds.has(block.id)) {
        usedClientInsertIds.add(block.id);
        clientInsertIdByTempId.set(tempId, block.id);
      }
    }
  }

  const normalizedCurrent: LocalBlock[] = effectiveCurrent.map((block) => ({
    id: effectiveIdMap.get(block.id)!,
    parentId: block.parentId !== null ? (effectiveIdMap.get(block.parentId) ?? null) : null,
    type: block.type,
    content: block.content,
  }));

  const targetParentMap = new Map<string, string | null>();
  for (const block of normalizedCurrent) {
    targetParentMap.set(block.id, block.parentId);
  }
  for (const block of normalizedCurrent) {
    let depth = 1;
    let cur = block.parentId;
    while (cur !== null) {
      depth += 1;
      if (depth > MAX_BLOCK_DEPTH) {
        throw new MaxBlockDepthError();
      }
      cur = targetParentMap.get(cur) ?? null;
    }
  }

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

  const serverParent = new Map<string, string | null>();
  const serverIndexInParent = new Map<string, number>();
  const serverSiblingCount = new Map<string | null, number>();

  for (const block of baseline) {
    const parent =
      block.parentBlockId !== null && baselineById.has(block.parentBlockId)
        ? block.parentBlockId
        : null;
    serverParent.set(block.id, parent);
    if (!deletedIds.has(block.id)) {
      const idx = serverSiblingCount.get(parent) ?? 0;
      serverIndexInParent.set(block.id, idx);
      serverSiblingCount.set(parent, idx + 1);
    }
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

  const targetChildrenByParent = new Map<string | null, LocalBlock[]>();
  const reparentedIds = new Set<string>();
  for (const block of normalizedCurrent) {
    if (baselineById.has(block.id) && (serverParent.get(block.id) ?? null) !== block.parentId) {
      reparentedIds.add(block.id);
    }
    const list = targetChildrenByParent.get(block.parentId);
    if (list) {
      list.push(block);
    } else {
      targetChildrenByParent.set(block.parentId, [block]);
    }
  }

  const visitedParents = new Set<string | null>();
  const parentQueue: (string | null)[] = [];
  if (targetChildrenByParent.has(null)) {
    visitedParents.add(null);
    parentQueue.push(null);
  }
  for (const pid of parentQueue) {
    const children = targetChildrenByParent.get(pid);
    if (!children) continue;
    for (const child of children) {
      if (targetChildrenByParent.has(child.id) && !visitedParents.has(child.id)) {
        visitedParents.add(child.id);
        parentQueue.push(child.id);
      }
    }
  }
  for (const pid of targetChildrenByParent.keys()) {
    if (!visitedParents.has(pid)) {
      visitedParents.add(pid);
      parentQueue.push(pid);
    }
  }

  const deletedWithSurvivingDescendant = new Set<string>();
  for (const block of baseline) {
    if (deletedIds.has(block.id)) continue;
    let anc = serverParent.get(block.id) ?? null;
    while (anc !== null) {
      if (deletedIds.has(anc)) {
        if (deletedWithSurvivingDescendant.has(anc)) break;
        deletedWithSurvivingDescendant.add(anc);
      }
      anc = serverParent.get(anc) ?? null;
    }
  }

  const baselineChildrenByParent = new Map<string | null, BlockResponse[]>();
  for (const block of baseline) {
    const parent = serverParent.get(block.id) ?? null;
    let list = baselineChildrenByParent.get(parent);
    if (!list) {
      list = [];
      baselineChildrenByParent.set(parent, list);
    }
    list.push(block);
  }

  const collectExpectedDeletedDescendants = (rootId: string): BlockVersionExpectation[] => {
    const descendants: BlockVersionExpectation[] = [];
    const queue = [...(baselineChildrenByParent.get(rootId) ?? [])];
    for (const child of queue) {
      if (!deletedIds.has(child.id)) {
        continue;
      }
      descendants.push({ blockId: child.id, baseVersion: child.version });
      const grandchildren = baselineChildrenByParent.get(child.id);
      if (grandchildren) {
        queue.push(...grandchildren);
      }
    }
    return descendants;
  };

  const earlyDeleteOps: BlockOpRequest[] = [];
  for (const block of baseline) {
    if (!deletedIds.has(block.id) || deletedWithSurvivingDescendant.has(block.id)) {
      continue;
    }
    const parentDeleted = block.parentBlockId !== null && deletedIds.has(block.parentBlockId);
    if (parentDeleted) {
      continue;
    }
    const expectedDescendants = collectExpectedDeletedDescendants(block.id);
    const op: BlockOpRequest = {
      op: 'delete',
      blockId: block.id,
      baseVersion: block.version,
      ...(expectedDescendants.length > 0 ? { expectedDescendants } : {}),
    };
    earlyDeleteOps.push(op);
    ops.push(op);
  }

  const structOps: BlockOpRequest[] = [];
  for (const targetParentId of parentQueue) {
    const children = targetChildrenByParent.get(targetParentId);
    if (!children || children.length === 0) continue;

    const sameParentIds: string[] = [];
    const sameParentOldIndices: number[] = [];
    for (const block of children) {
      if (baselineById.has(block.id) && (serverParent.get(block.id) ?? null) === targetParentId) {
        sameParentIds.push(block.id);
        sameParentOldIndices.push(serverIndexInParent.get(block.id)!);
      }
    }

    const lisPositions = computeLisIndices(sameParentOldIndices);
    const stationaryIds = new Set<string>();
    for (const pos of lisPositions) {
      stationaryIds.add(sameParentIds[pos]!);
    }

    let prevSiblingId: string | null = null;
    for (const block of children) {
      const isNew = !baselineById.has(block.id);
      if (isNew) {
        const clientBlockId = clientInsertIdByTempId.get(block.id);
        structOps.push({
          op: 'insert',
          ...(clientBlockId ? { blockId: clientBlockId } : {}),
          tempId: block.id,
          type: block.type,
          parentBlockId: targetParentId,
          afterBlockId: prevSiblingId,
          content: block.content,
        });
      } else if (!stationaryIds.has(block.id)) {
        const moveBaseVersion =
          expectedVersions.get(block.id) ?? baselineById.get(block.id)?.version ?? 1;
        structOps.push({
          op: 'move',
          blockId: block.id,
          parentBlockId: targetParentId,
          afterBlockId: prevSiblingId,
          baseVersion: moveBaseVersion,
        });
        expectedVersions.set(block.id, moveBaseVersion + 1);
      }
      prevSiblingId = block.id;
    }
  }

  const lateDeleteOps: BlockOpRequest[] = [];
  for (const block of baseline) {
    if (!deletedIds.has(block.id) || !deletedWithSurvivingDescendant.has(block.id)) {
      continue;
    }
    const parentDeleted = block.parentBlockId !== null && deletedIds.has(block.parentBlockId);
    if (parentDeleted) {
      continue;
    }
    const expectedDescendants = collectExpectedDeletedDescendants(block.id);
    lateDeleteOps.push({
      op: 'delete',
      blockId: block.id,
      baseVersion: block.version,
      ...(expectedDescendants.length > 0 ? { expectedDescendants } : {}),
    });
  }

  const combinedOps = [...structOps, ...lateDeleteOps];
  const orderedOps =
    reparentedIds.size > 0 && combinedOps.length > 1
      ? scheduleWithLiveTree(baseline, deletedIds, earlyDeleteOps, combinedOps, expectedVersions)
      : combinedOps;

  for (const op of orderedOps) {
    ops.push(op);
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

const MAX_BLOCK_DEPTH = 10;

function scheduleWithLiveTree(
  baseline: readonly BlockResponse[],
  deletedIds: ReadonlySet<string>,
  earlyDeleteOps: readonly BlockOpRequest[],
  plannedOps: readonly BlockOpRequest[],
  expectedVersions: Map<string, number>,
): BlockOpRequest[] {
  const baselineById = new Map<string, BlockResponse>();
  for (const b of baseline) {
    baselineById.set(b.id, b);
  }

  const liveParent = new Map<string, string | null>();
  const liveChildren = new Map<string | null, string[]>();
  const getChildren = (pid: string | null): string[] => {
    let list = liveChildren.get(pid);
    if (!list) {
      list = [];
      liveChildren.set(pid, list);
    }
    return list;
  };

  for (const b of baseline) {
    const parent =
      b.parentBlockId !== null && baselineById.has(b.parentBlockId) ? b.parentBlockId : null;
    liveParent.set(b.id, parent);
    getChildren(parent).push(b.id);
  }

  const depthOf = (id: string | null): number => {
    let depth = 0;
    let cur = id;
    while (cur !== null) {
      depth += 1;
      cur = liveParent.get(cur) ?? null;
    }
    return depth;
  };

  const subtreeHeight = (id: string): number => {
    let maxChild = 0;
    for (const childId of getChildren(id)) {
      const h = subtreeHeight(childId);
      if (h > maxChild) maxChild = h;
    }
    return 1 + maxChild;
  };

  const isLiveDescendant = (candidate: string | null, ancestorId: string): boolean => {
    let cur = candidate;
    while (cur !== null) {
      if (cur === ancestorId) return true;
      cur = liveParent.get(cur) ?? null;
    }
    return false;
  };

  const hasSurvivingDescendant = (id: string): boolean => {
    for (const childId of getChildren(id)) {
      if (!deletedIds.has(childId) || hasSurvivingDescendant(childId)) {
        return true;
      }
    }
    return false;
  };

  const applyLive = (op: BlockOpRequest) => {
    if (op.op === 'insert') {
      const id = op.tempId!;
      const parent = op.parentBlockId ?? null;
      liveParent.set(id, parent);
      const siblings = getChildren(parent);
      if (op.afterBlockId == null) {
        siblings.unshift(id);
      } else {
        const idx = siblings.indexOf(op.afterBlockId);
        siblings.splice(idx >= 0 ? idx + 1 : siblings.length, 0, id);
      }
    } else if (op.op === 'move') {
      const id = op.blockId!;
      const oldParent = liveParent.get(id) ?? null;
      const oldSiblings = getChildren(oldParent);
      const oldIdx = oldSiblings.indexOf(id);
      if (oldIdx >= 0) oldSiblings.splice(oldIdx, 1);

      const parent = op.parentBlockId ?? null;
      liveParent.set(id, parent);
      const siblings = getChildren(parent);
      if (op.afterBlockId == null) {
        siblings.unshift(id);
      } else {
        const idx = siblings.indexOf(op.afterBlockId);
        siblings.splice(idx >= 0 ? idx + 1 : siblings.length, 0, id);
      }
    } else if (op.op === 'delete') {
      const id = op.blockId!;
      const oldParent = liveParent.get(id) ?? null;
      const oldSiblings = getChildren(oldParent);
      const oldIdx = oldSiblings.indexOf(id);
      if (oldIdx >= 0) oldSiblings.splice(oldIdx, 1);
      const removeSubtree = (nodeId: string) => {
        for (const childId of [...getChildren(nodeId)]) {
          removeSubtree(childId);
        }
        liveChildren.delete(nodeId);
        liveParent.delete(nodeId);
      };
      removeSubtree(id);
    }
  };

  for (const earlyDelete of earlyDeleteOps) {
    applyLive(earlyDelete);
  }

  const pending: BlockOpRequest[] = plannedOps.map((op) => ({ ...op }));
  const pendingStructIds = new Set<string>();
  for (const op of pending) {
    if (op.op === 'insert') pendingStructIds.add(op.tempId!);
    else if (op.op === 'move') pendingStructIds.add(op.blockId!);
  }

  const canRun = (op: BlockOpRequest): boolean => {
    if (op.op === 'delete') {
      const id = op.blockId!;
      return liveParent.has(id) && !hasSurvivingDescendant(id);
    }
    const parent = op.parentBlockId ?? null;
    if (parent !== null && !liveParent.has(parent)) {
      return false;
    }
    const after = op.afterBlockId ?? null;
    if (after !== null) {
      if (!liveParent.has(after) || liveParent.get(after) !== parent || pendingStructIds.has(after)) {
        return false;
      }
    }
    if (op.op === 'insert') {
      return depthOf(parent) + 1 <= MAX_BLOCK_DEPTH;
    }
    const id = op.blockId!;
    if (!liveParent.has(id) || isLiveDescendant(parent, id)) {
      return false;
    }
    return depthOf(parent) + subtreeHeight(id) <= MAX_BLOCK_DEPTH;
  };

  const commitOp = (index: number, op: BlockOpRequest) => {
    pending.splice(index, 1);
    if (op.op === 'insert') pendingStructIds.delete(op.tempId!);
    else if (op.op === 'move') pendingStructIds.delete(op.blockId!);
    applyLive(op);
    result.push(op);
  };

  const result: BlockOpRequest[] = [];

  while (pending.length > 0) {
    // Prefer deletes that just became unblocked (shrinking depths), then first runnable op.
    let chosenIdx = -1;
    for (let i = 0; i < pending.length; i++) {
      if (pending[i]!.op === 'delete' && canRun(pending[i]!)) {
        chosenIdx = i;
        break;
      }
    }
    if (chosenIdx === -1) {
      for (let i = 0; i < pending.length; i++) {
        if (canRun(pending[i]!)) {
          chosenIdx = i;
          break;
        }
      }
    }

    if (chosenIdx !== -1) {
      commitOp(chosenIdx, pending[chosenIdx]!);
      continue;
    }

    // Deadlock breaker 1: a pending move into the same parent after a depth-blocked ancestor
    // (e.g. X1 -> C blocked by depth, X10 -> C after X1). Place X10 at the ancestor's
    // afterBlockId first so X10 detaches and X1 subsequently inserts before X10.
    let brokeDeadlock = false;
    for (let i = 0; i < pending.length; i++) {
      const op = pending[i]!;
      if (op.op !== 'move' || !op.afterBlockId) continue;
      const afterIdx = pending.findIndex(
        (other) =>
          other.op === 'move' &&
          other.blockId === op.afterBlockId &&
          (other.parentBlockId ?? null) === (op.parentBlockId ?? null) &&
          isLiveDescendant(op.blockId!, other.blockId!),
      );
      if (afterIdx !== -1) {
        const candidate: BlockOpRequest = {
          ...op,
          afterBlockId: pending[afterIdx]!.afterBlockId ?? null,
        };
        if (canRun(candidate)) {
          commitOp(i, candidate);
          brokeDeadlock = true;
          break;
        }
      }
    }
    if (brokeDeadlock) continue;

    // Deadlock breaker 2: temporarily evacuate a pending move to root, strongly preferring
    // a descendant of a depth-blocked pending move so the blocked subtree shrinks immediately.
    const depthBlockedAncestors = new Set<string>();
    for (const op of pending) {
      if (op.op !== 'move') continue;
      const parent = op.parentBlockId ?? null;
      const id = op.blockId!;
      if (
        (parent === null || liveParent.has(parent)) &&
        liveParent.has(id) &&
        !isLiveDescendant(parent, id) &&
        depthOf(parent) + subtreeHeight(id) > MAX_BLOCK_DEPTH
      ) {
        depthBlockedAncestors.add(id);
      }
    }

    let evacuateOp: BlockOpRequest | null = null;
    if (depthBlockedAncestors.size > 0) {
      for (const op of pending) {
        if (op.op !== 'move' || liveParent.get(op.blockId!) === null) continue;
        for (const blockedId of depthBlockedAncestors) {
          if (op.blockId !== blockedId && isLiveDescendant(op.blockId!, blockedId)) {
            evacuateOp = op;
            break;
          }
        }
        if (evacuateOp) break;
      }
    }
    if (!evacuateOp) {
      for (const op of pending) {
        if (op.op === 'move' && liveParent.get(op.blockId!) !== null) {
          evacuateOp = op;
          break;
        }
      }
    }

    if (evacuateOp) {
      const tempMove: BlockOpRequest = {
        op: 'move',
        blockId: evacuateOp.blockId!,
        parentBlockId: null,
        afterBlockId: null,
        baseVersion: evacuateOp.baseVersion!,
      };
      if (canRun(tempMove)) {
        applyLive(tempMove);
        result.push(tempMove);
        evacuateOp.baseVersion = (evacuateOp.baseVersion ?? 1) + 1;
        expectedVersions.set(evacuateOp.blockId!, evacuateOp.baseVersion + 1);
        brokeDeadlock = true;
      }
    }
    if (brokeDeadlock) continue;

    throw new Error('Unable to schedule block operations without violating tree constraints.');
  }

  return result;
}

function computeLisIndices(values: readonly number[]): Set<number> {
  const n = values.length;
  if (n === 0) return new Set();

  const tailIndices: number[] = [];
  const predecessors = new Int32Array(n).fill(-1);

  for (let i = 0; i < n; i++) {
    const val = values[i]!;
    let lo = 0;
    let hi = tailIndices.length;
    while (lo < hi) {
      const mid = (lo + hi) >>> 1;
      if (values[tailIndices[mid]!]! < val) {
        lo = mid + 1;
      } else {
        hi = mid;
      }
    }
    if (lo > 0) {
      predecessors[i] = tailIndices[lo - 1]!;
    }
    tailIndices[lo] = i;
  }

  const result = new Set<number>();
  let idx = tailIndices[tailIndices.length - 1]!;
  while (idx !== -1) {
    result.add(idx);
    idx = predecessors[idx]!;
  }
  return result;
}

export function hasBlockChanges(
  baseline: readonly BlockResponse[],
  current: readonly LocalBlock[],
): boolean {
  const effectiveCurrent = isSingleEmptyParagraph(current) ? [] : current;
  if (baseline.length !== effectiveCurrent.length) {
    return true;
  }
  if (baseline.length === 0) {
    return false;
  }

  const baselineById = new Map<string, BlockResponse>();
  const baselineOrderByParent = new Map<string | null, string[]>();
  for (const block of baseline) {
    baselineById.set(block.id, block);
  }
  for (const block of baseline) {
    const parent =
      block.parentBlockId !== null && baselineById.has(block.parentBlockId)
        ? block.parentBlockId
        : null;
    const list = baselineOrderByParent.get(parent);
    if (list) list.push(block.id);
    else baselineOrderByParent.set(parent, [block.id]);
  }

  const currentOrderByParent = new Map<string | null, string[]>();
  for (const block of effectiveCurrent) {
    const base = baselineById.get(block.id);
    if (!base) return true;
    const baseParent =
      base.parentBlockId !== null && baselineById.has(base.parentBlockId)
        ? base.parentBlockId
        : null;
    if (block.parentId !== baseParent || block.type !== base.type) {
      return true;
    }
    if (!contentsEqual(base.content, block.content)) {
      return true;
    }
    const list = currentOrderByParent.get(block.parentId);
    if (list) list.push(block.id);
    else currentOrderByParent.set(block.parentId, [block.id]);
  }

  for (const [parentId, baseIds] of baselineOrderByParent.entries()) {
    const curIds = currentOrderByParent.get(parentId);
    if (curIds?.length !== baseIds.length) return true;
    for (let i = 0; i < baseIds.length; i++) {
      if (baseIds[i] !== curIds[i]) return true;
    }
  }

  return false;
}
