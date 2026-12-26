using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Blocks.ApplyBlockOps;

public sealed class ApplyBlockOpsCommandHandler(
    IPageAccessResolver accessResolver,
    IBlockRepository blockRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ApplyBlockOpsCommand, Result<ApplyBlockOpsResponse>>
{
    public async Task<Result<ApplyBlockOpsResponse>> Handle(ApplyBlockOpsCommand command, CancellationToken cancellationToken)
    {
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var grant = await accessResolver.RequireWritePageAsync(command.PageId, cancellationToken, lockForUpdate: true);
        if (!grant.IsSuccess)
        {
            return grant.Error;
        }

        var page = grant.Value!.Page;
        if (page.IsTrashed)
        {
            return PageErrors.InTrash;
        }

        Dictionary<Guid, Block> blocksById;
        Dictionary<Guid, List<Block>> childrenByParent;
        Func<Guid, bool> hasChildren;
        int? unchangedPageBlockCount = null;
        if (command.Ops.All(op => op.Op == BlockOpNames.Update))
        {
            var ids = command.Ops.Select(op => Guid.TryParse(op.BlockId, out var id) ? id : Guid.Empty).ToArray();
            var targets = await blockRepository.ListUpdateTargetsAsync(page.Id, ids, cancellationToken);
            blocksById = targets.ToDictionary(target => target.Block.Id, target => target.Block);
            var parents = targets.Where(target => target.HasChildren).Select(target => target.Block.Id).ToHashSet();
            hasChildren = parents.Contains;
            unchangedPageBlockCount = targets.FirstOrDefault()?.PageBlockCount;
            childrenByParent = [];
        }
        else
        {
            var existingBlocks = await blockRepository.ListByPageAsync(page.Id, cancellationToken);
            blocksById = existingBlocks.ToDictionary(block => block.Id);
            childrenByParent = BuildChildrenMap(existingBlocks);
            hasChildren = id => childrenByParent.TryGetValue(id, out var children) && children.Count > 0;
        }

        var removedVersions = new Dictionary<Guid, long>();
        var tempIdMap = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var results = new List<BlockOpResultResponse>(command.Ops.Count);
        var now = timeProvider.GetUtcNow();
        var hasChanges = false;

        foreach (var op in command.Ops)
        {
            var stepResult = op.Op switch
            {
                BlockOpNames.Insert => ExecuteInsert(page.Id, op, blocksById, childrenByParent, tempIdMap),
                BlockOpNames.Update => ExecuteUpdate(op, blocksById, hasChildren, tempIdMap),
                BlockOpNames.Move => ExecuteMove(op, blocksById, childrenByParent, tempIdMap),
                BlockOpNames.Delete => ExecuteDelete(op, blocksById, childrenByParent, removedVersions, tempIdMap),
                _ => Error.Validation("block_op_invalid", $"Unknown op '{op.Op}'."),
            };

            if (!stepResult.IsSuccess)
            {
                unitOfWork.DiscardChanges();
                return stepResult.Error;
            }

            var (response, mutated) = stepResult.Value!;
            if (mutated)
            {
                hasChanges = true;
            }

            results.Add(response);
        }

        if ((unchangedPageBlockCount ?? blocksById.Count) > Block.MaxBlocksPerPage)
        {
            unitOfWork.DiscardChanges();
            return BlockErrors.MaxBlocksExceeded;
        }

        if (hasChanges)
        {
            page.MarkContentChanged(now);
        }

        try
        {
            var saveResult = await unitOfWork.TrySaveAsync(cancellationToken);
            if (!saveResult.IsSuccess)
            {
                unitOfWork.DiscardChanges();
                return saveResult.Error;
            }
        }
        catch (UniqueConstraintViolationException ex) when (string.Equals(ex.ConstraintName, "PK_Blocks", StringComparison.Ordinal))
        {
            unitOfWork.DiscardChanges();
            return BlockErrors.VersionConflict;
        }

        await transaction.CommitAsync(cancellationToken);

        return Result.Success(new ApplyBlockOpsResponse(results, page.UpdatedAtUtc));
    }

    private Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteInsert(
        Guid pageId,
        BlockOpRequest op,
        Dictionary<Guid, Block> blocksById,
        Dictionary<Guid, List<Block>> childrenByParent,
        Dictionary<string, Guid> tempIdMap
    )
    {
        string? tempId = null;
        if (!string.IsNullOrWhiteSpace(op.TempId))
        {
            tempId = op.TempId.Trim();
            if (Guid.TryParse(tempId, out _))
            {
                return BlockErrors.InvalidTempId(tempId);
            }

            if (tempIdMap.ContainsKey(tempId))
            {
                return BlockErrors.DuplicateTempId(tempId);
            }
        }

        if (!BlockPayloadSerializer.TryNormalize(op.Type!, op.Content!.Value, out var normalized, out var payloadError))
        {
            return payloadError!;
        }

        var placement = ResolvePlacement(op.ParentBlockId, op.AfterBlockId, excludeBlockId: null, blocksById, childrenByParent, tempIdMap);
        if (!placement.IsSuccess)
        {
            return placement.Error;
        }

        var (parentId, insertIndex, siblings) = placement.Value!;
        if (parentId is { } resolvedParentId)
        {
            var parent = blocksById[resolvedParentId];
            if (!BlockTypes.CanHaveChildren(parent.Type))
            {
                return BlockErrors.ParentCannotHaveChildren(parent.Type);
            }

            if (TreeHierarchy.DepthOf(parent.Id, blocksById, b => b.ParentBlockId) + 1 > Block.MaxDepth)
            {
                return BlockErrors.MaxDepthExceeded;
            }
        }

        Guid? requestedId = null;
        if (op.BlockId is not null)
        {
            if (!Guid.TryParse(op.BlockId.Trim(), out var parsedId) || parsedId == Guid.Empty)
            {
                return BlockErrors.InvalidPayload("BlockId for insert must be a non-empty GUID.");
            }

            if (blocksById.ContainsKey(parsedId))
            {
                return BlockErrors.VersionConflict;
            }

            requestedId = parsedId;
        }

        var sortKey = SortKeys.KeyForInsert(siblings, insertIndex);
        var block = Block.Create(pageId, parentId, op.Type!, normalized!.ContentJson, normalized.PlainText, sortKey, requestedId);

        blocksById[block.Id] = block;
        siblings.Insert(insertIndex, block);
        blockRepository.Add(block);

        if (tempId is not null)
        {
            tempIdMap[tempId] = block.Id;
        }

        return Result.Success((new BlockOpResultResponse(BlockOpNames.Insert, block.Id, tempId, block.Version), true));
    }

    private static Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteUpdate(
        BlockOpRequest op,
        Dictionary<Guid, Block> blocksById,
        Func<Guid, bool> hasChildren,
        Dictionary<string, Guid> tempIdMap
    )
    {
        var target = ResolveExistingBlock(op.BlockId!, blocksById, tempIdMap, BlockErrors.NotFound);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        var block = target.Value!;
        if (block.Version != op.BaseVersion!.Value)
        {
            return BlockErrors.VersionConflict;
        }

        var targetType = string.IsNullOrWhiteSpace(op.Type) ? block.Type : op.Type;
        if (!BlockTypes.CanHaveChildren(targetType) && hasChildren(block.Id))
        {
            return BlockErrors.TypeChangeHasChildren;
        }

        if (!BlockPayloadSerializer.TryNormalize(targetType, op.Content!.Value, out var normalized, out var payloadError))
        {
            return payloadError!;
        }

        var mutated = block.Update(targetType, normalized!.ContentJson, normalized.PlainText);
        return Result.Success((new BlockOpResultResponse(BlockOpNames.Update, block.Id, null, block.Version), mutated));
    }

    private static Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteMove(
        BlockOpRequest op,
        Dictionary<Guid, Block> blocksById,
        Dictionary<Guid, List<Block>> childrenByParent,
        Dictionary<string, Guid> tempIdMap
    )
    {
        var target = ResolveExistingBlock(op.BlockId!, blocksById, tempIdMap, BlockErrors.NotFound);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        var block = target.Value!;
        if (block.Version != op.BaseVersion!.Value)
        {
            return BlockErrors.VersionConflict;
        }

        var placement = ResolvePlacement(
            op.ParentBlockId,
            op.AfterBlockId,
            excludeBlockId: block.Id,
            blocksById,
            childrenByParent,
            tempIdMap
        );
        if (!placement.IsSuccess)
        {
            return placement.Error;
        }

        var (parentId, insertIndex, targetSiblings) = placement.Value!;
        if (parentId is { } resolvedParentId)
        {
            if (TreeHierarchy.IsDescendant(block.Id, resolvedParentId, blocksById, b => b.ParentBlockId))
            {
                return BlockErrors.CycleDetected;
            }

            var parent = blocksById[resolvedParentId];
            if (!BlockTypes.CanHaveChildren(parent.Type))
            {
                return BlockErrors.ParentCannotHaveChildren(parent.Type);
            }

            var newSubtreeDepth =
                TreeHierarchy.DepthOf(parent.Id, blocksById, b => b.ParentBlockId) + SubtreeHeight(block.Id, childrenByParent);
            if (newSubtreeDepth > Block.MaxDepth)
            {
                return BlockErrors.MaxDepthExceeded;
            }
        }

        var oldSiblings = GetOrCreateChildren(childrenByParent, block.ParentBlockId);
        var oldIndex = oldSiblings.IndexOf(block);
        if (parentId == block.ParentBlockId && oldIndex == insertIndex)
        {
            return Result.Success((new BlockOpResultResponse(BlockOpNames.Move, block.Id, null, block.Version), false));
        }

        oldSiblings.RemoveAt(oldIndex);
        if (parentId == block.ParentBlockId)
        {
            targetSiblings = oldSiblings;
        }

        var sortKey = SortKeys.KeyForInsert(targetSiblings, insertIndex);
        var mutated = block.MoveTo(parentId, sortKey);
        targetSiblings.Insert(insertIndex, block);

        return Result.Success((new BlockOpResultResponse(BlockOpNames.Move, block.Id, null, block.Version), mutated));
    }

    private Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteDelete(
        BlockOpRequest op,
        Dictionary<Guid, Block> blocksById,
        Dictionary<Guid, List<Block>> childrenByParent,
        Dictionary<Guid, long> removedVersions,
        Dictionary<string, Guid> tempIdMap
    )
    {
        var target = ResolveExistingBlock(op.BlockId!, blocksById, tempIdMap, BlockErrors.NotFound);
        if (!target.IsSuccess)
        {
            return ExecuteAlreadyRemovedDelete(op, removedVersions, tempIdMap, target.Error!);
        }

        var block = target.Value!;
        if (block.Version != op.BaseVersion!.Value)
        {
            return BlockErrors.VersionConflict;
        }

        var toDelete = CollectSubtree(block, childrenByParent);
        if (!MatchesExpectedDescendants(toDelete, op.ExpectedDescendants))
        {
            return BlockErrors.VersionConflict;
        }

        foreach (var item in toDelete)
        {
            blocksById.Remove(item.Id);
            removedVersions[item.Id] = item.Version;
            if (childrenByParent.TryGetValue(ParentKey(item.ParentBlockId), out var parentList))
            {
                parentList.Remove(item);
            }
            childrenByParent.Remove(item.Id);
        }

        blockRepository.RemoveRange(toDelete);

        return Result.Success((new BlockOpResultResponse(BlockOpNames.Delete, block.Id, null, null), true));
    }

    private static Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteAlreadyRemovedDelete(
        BlockOpRequest op,
        Dictionary<Guid, long> removedVersions,
        Dictionary<string, Guid> tempIdMap,
        Error fallbackError
    )
    {
        var trimmed = op.BlockId!.Trim();
        Guid? resolvedRemovedId =
            Guid.TryParse(trimmed, out var parsedId) ? parsedId
            : tempIdMap.TryGetValue(trimmed, out var mappedId) ? mappedId
            : null;

        if (resolvedRemovedId is not { } alreadyRemovedId || !removedVersions.TryGetValue(alreadyRemovedId, out var removedVersion))
        {
            return fallbackError;
        }

        if (removedVersion != op.BaseVersion!.Value)
        {
            return BlockErrors.VersionConflict;
        }

        if (
            op.ExpectedDescendants is { Count: > 0 } expectedRemoved
            && expectedRemoved.Any(item =>
                !removedVersions.TryGetValue(item.BlockId, out var removedDescVersion) || removedDescVersion != item.BaseVersion
            )
        )
        {
            return BlockErrors.VersionConflict;
        }

        return Result.Success((new BlockOpResultResponse(BlockOpNames.Delete, alreadyRemovedId, null, null), false));
    }

    private static bool MatchesExpectedDescendants(List<Block> subtree, IReadOnlyList<BlockVersionExpectation>? expectedDescendants)
    {
        var expectedCount = expectedDescendants?.Count ?? 0;
        if (subtree.Count - 1 != expectedCount)
        {
            return false;
        }

        if (expectedCount == 0)
        {
            return true;
        }

        var expectedById = new Dictionary<Guid, long>(expectedCount);
        foreach (var item in expectedDescendants!)
        {
            if (!expectedById.TryAdd(item.BlockId, item.BaseVersion))
            {
                return false;
            }
        }

        for (var i = 1; i < subtree.Count; i++)
        {
            var descendant = subtree[i];
            if (!expectedById.TryGetValue(descendant.Id, out var expectedVersion) || descendant.Version != expectedVersion)
            {
                return false;
            }
        }

        return true;
    }

    private static Result<(Guid? ParentId, int InsertIndex, List<Block> Siblings)> ResolvePlacement(
        string? rawParentId,
        string? rawAfterId,
        Guid? excludeBlockId,
        Dictionary<Guid, Block> blocksById,
        Dictionary<Guid, List<Block>> childrenByParent,
        Dictionary<string, Guid> tempIdMap
    )
    {
        if (rawParentId is not null && string.IsNullOrWhiteSpace(rawParentId))
        {
            return BlockErrors.InvalidPayload("ParentBlockId cannot be empty; use null for root.");
        }

        if (rawAfterId is not null && string.IsNullOrWhiteSpace(rawAfterId))
        {
            return BlockErrors.InvalidPayload("AfterBlockId cannot be empty; use null for the first position.");
        }

        Guid? parentId = null;
        if (rawParentId is not null)
        {
            var parentResult = ResolveExistingBlock(rawParentId, blocksById, tempIdMap, BlockErrors.ParentNotFound);
            if (!parentResult.IsSuccess)
            {
                return parentResult.Error;
            }
            parentId = parentResult.Value!.Id;
        }

        Block? afterBlock = null;
        if (rawAfterId is not null)
        {
            var afterResult = ResolveExistingBlock(rawAfterId, blocksById, tempIdMap, BlockErrors.AfterBlockNotFound);
            if (!afterResult.IsSuccess)
            {
                return afterResult.Error;
            }
            afterBlock = afterResult.Value!;

            if (afterBlock.Id == excludeBlockId || afterBlock.ParentBlockId != parentId)
            {
                return BlockErrors.AfterBlockNotFound;
            }
        }

        var parentSiblings = GetOrCreateChildren(childrenByParent, parentId);
        var siblings = excludeBlockId is null
            ? parentSiblings
            : parentSiblings.Where(candidate => candidate.Id != excludeBlockId.Value).ToList();

        int insertIndex;
        if (afterBlock is null)
        {
            insertIndex = 0;
        }
        else
        {
            var afterIndex = siblings.FindIndex(candidate => candidate.Id == afterBlock.Id);
            if (afterIndex < 0)
            {
                return BlockErrors.AfterBlockNotFound;
            }
            insertIndex = afterIndex + 1;
        }

        return Result.Success((parentId, insertIndex, siblings));
    }

    private static Result<Block> ResolveExistingBlock(
        string rawId,
        Dictionary<Guid, Block> blocksById,
        Dictionary<string, Guid> tempIdMap,
        Error notFoundError
    )
    {
        var trimmed = rawId.Trim();
        if (Guid.TryParse(trimmed, out var guid))
        {
            return blocksById.TryGetValue(guid, out var found) ? Result.Success(found) : notFoundError;
        }

        if (tempIdMap.TryGetValue(trimmed, out var mappedId))
        {
            return blocksById.TryGetValue(mappedId, out var found) ? Result.Success(found) : notFoundError;
        }

        return BlockErrors.UnknownTempId(trimmed);
    }

    private static Guid ParentKey(Guid? parentBlockId) => parentBlockId ?? Guid.Empty;

    private static Dictionary<Guid, List<Block>> BuildChildrenMap(IReadOnlyList<Block> blocks)
    {
        var map = new Dictionary<Guid, List<Block>>();
        foreach (var block in blocks)
        {
            GetOrCreateChildren(map, block.ParentBlockId).Add(block);
        }

        foreach (var list in map.Values)
        {
            list.Sort(
                (a, b) =>
                {
                    var cmp = string.CompareOrdinal(a.SortKey, b.SortKey);
                    return cmp != 0 ? cmp : a.Id.CompareTo(b.Id);
                }
            );
        }

        return map;
    }

    private static List<Block> GetOrCreateChildren(Dictionary<Guid, List<Block>> childrenByParent, Guid? parentBlockId)
    {
        var key = ParentKey(parentBlockId);
        if (!childrenByParent.TryGetValue(key, out var list))
        {
            list = [];
            childrenByParent[key] = list;
        }

        return list;
    }

    private static int SubtreeHeight(Guid rootId, Dictionary<Guid, List<Block>> childrenByParent)
    {
        var maxHeight = 0;
        var visited = new HashSet<Guid>();
        var stack = new Stack<(Guid Id, int Depth)>();
        stack.Push((rootId, 1));

        while (stack.Count > 0)
        {
            var (id, depth) = stack.Pop();
            if (!visited.Add(id))
            {
                continue;
            }

            if (depth > maxHeight)
            {
                maxHeight = depth;
            }

            if (childrenByParent.TryGetValue(id, out var children))
            {
                foreach (var child in children)
                {
                    stack.Push((child.Id, depth + 1));
                }
            }
        }

        return maxHeight;
    }

    private static List<Block> CollectSubtree(Block root, Dictionary<Guid, List<Block>> childrenByParent)
    {
        var result = new List<Block>();
        var visited = new HashSet<Guid>();
        var queue = new Queue<Block>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!visited.Add(current.Id))
            {
                continue;
            }

            result.Add(current);

            if (childrenByParent.TryGetValue(current.Id, out var children))
            {
                foreach (var child in children)
                {
                    queue.Enqueue(child);
                }
            }
        }

        return result;
    }
}
