import type { BlockVersionExpectation } from '@core/api';
import {
  CONTAINER_BLOCK_TYPES,
  type BlockContent,
  type BlockOpRequest,
  type BlockResponse,
} from '@core/blocks/block-api';
import { createTempBlockId, isGuid, type LocalBlock } from './block-adapter';

const MAX_BLOCK_DEPTH = 10;

export class MaxBlockDepthError extends Error {
  constructor() {
    super('Blocks cannot be nested more than 10 levels deep.');
    this.name = 'MaxBlockDepthError';
  }
}

interface NormalizedBlocks {
  blocks: LocalBlock[];
  clientInsertIdByTempId: Map<string, string>;
}

interface ContentUpdatePlan {
  updateOps: BlockOpRequest[];
  deferredLeafTypeUpdates: LocalBlock[];
  expectedVersions: Map<string, number>;
}

interface TreeMoveAndDeletePlan {
  serverParent: Map<string, string | null>;
  deletedIds: Set<string>;
  reparentedIds: Set<string>;
  earlyDeleteOps: BlockOpRequest[];
  structOps: BlockOpRequest[];
  lateDeleteOps: BlockOpRequest[];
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

function normalizeBlockIds(
  baselineById: ReadonlyMap<string, BlockResponse>,
  effectiveCurrent: readonly LocalBlock[],
): NormalizedBlocks {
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

  const blocks: LocalBlock[] = effectiveCurrent.map((block) => ({
    id: effectiveIdMap.get(block.id)!,
    parentId: block.parentId !== null ? (effectiveIdMap.get(block.parentId) ?? null) : null,
    type: block.type,
    content: block.content,
  }));

  return { blocks, clientInsertIdByTempId };
}

function validateMaxDepth(blocks: readonly LocalBlock[]): void {
  const targetParentMap = new Map<string, string | null>();
  for (const block of blocks) {
    targetParentMap.set(block.id, block.parentId);
  }
  for (const block of blocks) {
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
}

function planContentUpdates(
  baseline: readonly BlockResponse[],
  baselineById: ReadonlyMap<string, BlockResponse>,
  normalizedCurrent: readonly LocalBlock[],
): ContentUpdatePlan {
  const updateOps: BlockOpRequest[] = [];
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

    updateOps.push({
      op: 'update',
      blockId: block.id,
      ...(typeChanged ? { type: block.type } : {}),
      content: block.content,
      baseVersion: base.version,
    });
    expectedVersions.set(block.id, base.version + 1);
  }

  return { updateOps, deferredLeafTypeUpdates, expectedVersions };
}

function buildParentQueue(targetChildrenByParent: ReadonlyMap<string | null, LocalBlock[]>): (string | null)[] {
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

  return parentQueue;
}

function planTreeMovesAndDeletes(
  baseline: readonly BlockResponse[],
  baselineById: ReadonlyMap<string, BlockResponse>,
  normalizedCurrent: readonly LocalBlock[],
  clientInsertIdByTempId: ReadonlyMap<string, string>,
  expectedVersions: Map<string, number>,
): TreeMoveAndDeletePlan {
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
  const baselineChildrenByParent = new Map<string | null, BlockResponse[]>();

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
    let children = baselineChildrenByParent.get(parent);
    if (!children) {
      children = [];
      baselineChildrenByParent.set(parent, children);
    }
    children.push(block);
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

  const parentQueue = buildParentQueue(targetChildrenByParent);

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
  const lateDeleteOps: BlockOpRequest[] = [];

  for (const block of baseline) {
    if (!deletedIds.has(block.id)) {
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
    if (deletedWithSurvivingDescendant.has(block.id)) {
      lateDeleteOps.push(op);
    } else {
      earlyDeleteOps.push(op);
    }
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

  return {
    serverParent,
    deletedIds,
    reparentedIds,
    earlyDeleteOps,
    structOps,
    lateDeleteOps,
  };
}

function scheduleOpsTopologically(
  plan: TreeMoveAndDeletePlan,
  expectedVersions: Map<string, number>,
): BlockOpRequest[] {
  if (plan.reparentedIds.size > 0 && plan.structOps.length + plan.lateDeleteOps.length > 1) {
    return scheduleWithLiveTree(
      plan.serverParent,
      plan.deletedIds,
      plan.earlyDeleteOps,
      [...plan.structOps],
      [...plan.lateDeleteOps],
      expectedVersions,
    );
  }
  return [...plan.structOps, ...plan.lateDeleteOps];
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

  const normalized = normalizeBlockIds(baselineById, effectiveCurrent);
  validateMaxDepth(normalized.blocks);

  const { updateOps, deferredLeafTypeUpdates, expectedVersions } = planContentUpdates(
    baseline,
    baselineById,
    normalized.blocks,
  );

  const treePlan = planTreeMovesAndDeletes(
    baseline,
    baselineById,
    normalized.blocks,
    normalized.clientInsertIdByTempId,
    expectedVersions,
  );

  const scheduledOps = scheduleOpsTopologically(treePlan, expectedVersions);

  const ops: BlockOpRequest[] = [...updateOps, ...treePlan.earlyDeleteOps, ...scheduledOps];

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

function scheduleWithLiveTree(
  serverParent: ReadonlyMap<string, string | null>,
  deletedIds: ReadonlySet<string>,
  earlyDeleteOps: readonly BlockOpRequest[],
  pending: BlockOpRequest[],
  pendingDeletes: BlockOpRequest[],
  expectedVersions: Map<string, number>,
): BlockOpRequest[] {
  const liveParent = new Map(serverParent);
  const liveChildren = new Map<string, Set<string>>();

  const addChild = (parent: string | null, id: string) => {
    if (parent === null) return;
    let children = liveChildren.get(parent);
    if (!children) {
      children = new Set();
      liveChildren.set(parent, children);
    }
    children.add(id);
  };

  for (const [id, parent] of liveParent) {
    addChild(parent, id);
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
    for (const childId of liveChildren.get(id) ?? []) {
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
    for (const childId of liveChildren.get(id) ?? []) {
      if (!deletedIds.has(childId) || hasSurvivingDescendant(childId)) {
        return true;
      }
    }
    return false;
  };

  const removeSubtree = (id: string) => {
    for (const childId of liveChildren.get(id) ?? []) {
      removeSubtree(childId);
    }
    liveChildren.delete(id);
    liveParent.delete(id);
  };

  const applyLive = (op: BlockOpRequest) => {
    const id = op.op === 'insert' ? op.tempId! : op.blockId!;
    const oldParent = liveParent.get(id);
    if (oldParent != null) liveChildren.get(oldParent)?.delete(id);

    if (op.op === 'delete') {
      removeSubtree(id);
    } else {
      const parent = op.parentBlockId ?? null;
      liveParent.set(id, parent);
      addChild(parent, id);
    }
  };

  for (const earlyDelete of earlyDeleteOps) {
    applyLive(earlyDelete);
  }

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

  while (pending.length > 0 || pendingDeletes.length > 0) {
    const deleteIndex = pendingDeletes.length ? pendingDeletes.findIndex(canRun) : -1;
    if (deleteIndex !== -1) {
      const op = pendingDeletes.splice(deleteIndex, 1)[0]!;
      applyLive(op);
      result.push(op);
      continue;
    }

    const chosenIdx = pending.findIndex(canRun);
    if (chosenIdx !== -1) {
      commitOp(chosenIdx, pending[chosenIdx]!);
      continue;
    }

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
