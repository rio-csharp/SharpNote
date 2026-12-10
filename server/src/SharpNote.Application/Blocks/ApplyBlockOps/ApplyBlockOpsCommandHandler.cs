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

        if (!page.CanHaveContent)
        {
            return BlockErrors.PageCannotHaveContent;
        }

        if (page.IsArchived)
        {
            return BlockErrors.PageArchived;
        }

        var existingBlocks = await blockRepository.ListByPageAsync(page.Id, cancellationToken);
        var initialSortKeys = existingBlocks.ToDictionary(block => block.Id, block => block.SortKey);
        var blocksById = existingBlocks.ToDictionary(block => block.Id);
        var removedVersions = new Dictionary<Guid, long>();
        var tempIdMap = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var results = new List<BlockOpResultResponse>(command.Ops.Count);
        var now = timeProvider.GetUtcNow();

        foreach (var op in command.Ops)
        {
            var stepResult = op.Op switch
            {
                BlockOpNames.Insert => ExecuteInsert(page.Id, op, blocksById, tempIdMap, now),
                BlockOpNames.Update => ExecuteUpdate(op, blocksById, tempIdMap, now),
                BlockOpNames.Move => ExecuteMove(op, blocksById, tempIdMap, now),
                BlockOpNames.Delete => ExecuteDelete(op, blocksById, removedVersions, tempIdMap),
                _ => Error.Validation("block_op_invalid", $"Unknown op '{op.Op}'."),
            };

            if (!stepResult.IsSuccess)
            {
                return stepResult.Error;
            }

            results.Add(stepResult.Value!);
        }

        page.Touch(now);

        try
        {
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConcurrencyConflictException)
        {
            return CommonErrors.ConcurrencyConflict;
        }

        await transaction.CommitAsync(cancellationToken);

        var finalResults = results
            .Select(result =>
                result.Op != BlockOpNames.Delete && blocksById.TryGetValue(result.BlockId, out var current)
                    ? result with
                    {
                        SortKey = current.SortKey,
                    }
                    : result
            )
            .ToList();

        var reportedSortKeyIds = finalResults
            .Where(result => result.Op != BlockOpNames.Delete && result.SortKey is not null)
            .Select(result => result.BlockId)
            .ToHashSet();

        var rekeyed = blocksById
            .Values.Where(block =>
                !reportedSortKeyIds.Contains(block.Id)
                && initialSortKeys.TryGetValue(block.Id, out var previousSortKey)
                && !string.Equals(previousSortKey, block.SortKey, StringComparison.Ordinal)
            )
            .OrderBy(block => block.SortKey, StringComparer.Ordinal)
            .ThenBy(block => block.Id)
            .Select(block => new RekeyedBlockResponse(block.Id, block.SortKey))
            .ToList();

        return Result.Success(new ApplyBlockOpsResponse(finalResults, rekeyed, page.UpdatedAtUtc));
    }

    private Result<BlockOpResultResponse> ExecuteInsert(
        Guid pageId,
        BlockOpRequest op,
        Dictionary<Guid, Block> blocksById,
        Dictionary<string, Guid> tempIdMap,
        DateTimeOffset now
    )
    {
        if (blocksById.Count >= Block.MaxBlocksPerPage)
        {
            return BlockErrors.MaxBlocksExceeded;
        }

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

        var placement = ResolvePlacement(
            op.ParentBlockId,
            op.AfterBlockId,
            excludeBlockId: null,
            appendWhenAfterOmitted: true,
            blocksById,
            tempIdMap
        );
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

            if (GetDepth(parent, blocksById) + 1 > Block.MaxDepth)
            {
                return BlockErrors.MaxDepthExceeded;
            }
        }

        var sortKey = BlockSortKeys.KeyForInsert(siblings, insertIndex);
        var block = Block.Create(pageId, parentId, op.Type!, normalized!.ContentJson, normalized.PlainText, sortKey, now);

        blocksById[block.Id] = block;
        blockRepository.Add(block);

        if (tempId is not null)
        {
            tempIdMap[tempId] = block.Id;
        }

        return Result.Success(new BlockOpResultResponse(BlockOpNames.Insert, block.Id, tempId, block.SortKey, block.Version));
    }

    private static Result<BlockOpResultResponse> ExecuteUpdate(
        BlockOpRequest op,
        Dictionary<Guid, Block> blocksById,
        Dictionary<string, Guid> tempIdMap,
        DateTimeOffset now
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
        if (!BlockTypes.CanHaveChildren(targetType) && HasChildren(block.Id, blocksById))
        {
            return BlockErrors.TypeChangeHasChildren;
        }

        if (!BlockPayloadSerializer.TryNormalize(targetType, op.Content!.Value, out var normalized, out var payloadError))
        {
            return payloadError!;
        }

        block.Update(targetType, normalized!.ContentJson, normalized.PlainText, now);
        return Result.Success(new BlockOpResultResponse(BlockOpNames.Update, block.Id, null, block.SortKey, block.Version));
    }

    private static Result<BlockOpResultResponse> ExecuteMove(
        BlockOpRequest op,
        Dictionary<Guid, Block> blocksById,
        Dictionary<string, Guid> tempIdMap,
        DateTimeOffset now
    )
    {
        var target = ResolveExistingBlock(op.BlockId!, blocksById, tempIdMap, BlockErrors.NotFound);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        var block = target.Value!;
        if (op.BaseVersion is { } expectedVersion && block.Version != expectedVersion)
        {
            return BlockErrors.VersionConflict;
        }

        var placement = ResolvePlacement(
            op.ParentBlockId,
            op.AfterBlockId,
            excludeBlockId: block.Id,
            appendWhenAfterOmitted: false,
            blocksById,
            tempIdMap
        );
        if (!placement.IsSuccess)
        {
            return placement.Error;
        }

        var (parentId, insertIndex, siblings) = placement.Value!;
        if (parentId is { } resolvedParentId)
        {
            if (resolvedParentId == block.Id || IsDescendant(resolvedParentId, block.Id, blocksById))
            {
                return BlockErrors.CycleDetected;
            }

            var parent = blocksById[resolvedParentId];
            if (!BlockTypes.CanHaveChildren(parent.Type))
            {
                return BlockErrors.ParentCannotHaveChildren(parent.Type);
            }

            var newSubtreeDepth = GetDepth(parent, blocksById) + GetSubtreeHeight(block.Id, blocksById);
            if (newSubtreeDepth > Block.MaxDepth)
            {
                return BlockErrors.MaxDepthExceeded;
            }
        }

        var sortKey = BlockSortKeys.KeyForInsert(siblings, insertIndex);
        block.MoveTo(parentId, sortKey, now);

        return Result.Success(new BlockOpResultResponse(BlockOpNames.Move, block.Id, null, block.SortKey, block.Version));
    }

    private Result<BlockOpResultResponse> ExecuteDelete(
        BlockOpRequest op,
        Dictionary<Guid, Block> blocksById,
        Dictionary<Guid, long> removedVersions,
        Dictionary<string, Guid> tempIdMap
    )
    {
        var target = ResolveExistingBlock(op.BlockId!, blocksById, tempIdMap, BlockErrors.NotFound);
        if (!target.IsSuccess)
        {
            var trimmed = op.BlockId!.Trim();
            Guid? resolvedRemovedId =
                Guid.TryParse(trimmed, out var parsedId) ? parsedId
                : tempIdMap.TryGetValue(trimmed, out var mappedId) ? mappedId
                : null;

            if (resolvedRemovedId is { } alreadyRemovedId && removedVersions.TryGetValue(alreadyRemovedId, out var removedVersion))
            {
                if (op.BaseVersion is { } expectedRemovedVersion && removedVersion != expectedRemovedVersion)
                {
                    return BlockErrors.VersionConflict;
                }

                return Result.Success(new BlockOpResultResponse(BlockOpNames.Delete, alreadyRemovedId, null, null, null));
            }

            return target.Error;
        }

        var block = target.Value!;
        if (op.BaseVersion is { } expectedVersion && block.Version != expectedVersion)
        {
            return BlockErrors.VersionConflict;
        }

        var toDelete = CollectSubtree(block.Id, blocksById);
        foreach (var item in toDelete)
        {
            blocksById.Remove(item.Id);
            removedVersions[item.Id] = item.Version;
        }

        blockRepository.RemoveRange(toDelete);

        return Result.Success(new BlockOpResultResponse(BlockOpNames.Delete, block.Id, null, null, null));
    }

    private static Result<(Guid? ParentId, int InsertIndex, List<Block> Siblings)> ResolvePlacement(
        string? rawParentId,
        string? rawAfterId,
        Guid? excludeBlockId,
        bool appendWhenAfterOmitted,
        Dictionary<Guid, Block> blocksById,
        Dictionary<string, Guid> tempIdMap
    )
    {
        Guid? parentId = null;
        if (!string.IsNullOrWhiteSpace(rawParentId))
        {
            var parentResult = ResolveExistingBlock(rawParentId, blocksById, tempIdMap, BlockErrors.ParentNotFound);
            if (!parentResult.IsSuccess)
            {
                return parentResult.Error;
            }
            parentId = parentResult.Value!.Id;
        }

        Block? afterBlock = null;
        if (!string.IsNullOrWhiteSpace(rawAfterId))
        {
            var afterResult = ResolveExistingBlock(rawAfterId, blocksById, tempIdMap, BlockErrors.AfterBlockNotFound);
            if (!afterResult.IsSuccess)
            {
                return afterResult.Error;
            }
            afterBlock = afterResult.Value!;

            if (afterBlock.Id == excludeBlockId)
            {
                return BlockErrors.AfterBlockNotFound;
            }

            if (string.IsNullOrWhiteSpace(rawParentId))
            {
                parentId = afterBlock.ParentBlockId;
            }
            else if (afterBlock.ParentBlockId != parentId)
            {
                return BlockErrors.AfterBlockNotFound;
            }
        }

        var siblings = blocksById
            .Values.Where(candidate => candidate.ParentBlockId == parentId && candidate.Id != excludeBlockId)
            .OrderBy(candidate => candidate.SortKey, StringComparer.Ordinal)
            .ThenBy(candidate => candidate.Id)
            .ToList();

        int insertIndex;
        if (afterBlock is null)
        {
            insertIndex = appendWhenAfterOmitted && rawAfterId is null ? siblings.Count : 0;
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

    private static bool HasChildren(Guid blockId, Dictionary<Guid, Block> blocksById) =>
        blocksById.Values.Any(candidate => candidate.ParentBlockId == blockId);

    private static int GetDepth(Block block, Dictionary<Guid, Block> blocksById)
    {
        var depth = 1;
        var visited = new HashSet<Guid> { block.Id };
        var current = block;
        while (current.ParentBlockId is { } parentId && visited.Add(parentId) && blocksById.TryGetValue(parentId, out var parent))
        {
            depth++;
            current = parent;
        }

        return depth;
    }

    private static int GetSubtreeHeight(Guid rootId, Dictionary<Guid, Block> blocksById) => GetSubtreeHeight(rootId, blocksById, []);

    private static int GetSubtreeHeight(Guid rootId, Dictionary<Guid, Block> blocksById, HashSet<Guid> visited)
    {
        if (!visited.Add(rootId))
        {
            return 0;
        }

        var maxChildHeight = 0;
        foreach (var candidate in blocksById.Values)
        {
            if (candidate.ParentBlockId == rootId)
            {
                var height = GetSubtreeHeight(candidate.Id, blocksById, visited);
                if (height > maxChildHeight)
                {
                    maxChildHeight = height;
                }
            }
        }

        return maxChildHeight + 1;
    }

    private static bool IsDescendant(Guid candidateId, Guid ancestorId, Dictionary<Guid, Block> blocksById)
    {
        var visited = new HashSet<Guid>();
        var currentId = (Guid?)candidateId;
        while (currentId is { } id && visited.Add(id) && blocksById.TryGetValue(id, out var block))
        {
            if (block.ParentBlockId == ancestorId)
            {
                return true;
            }
            currentId = block.ParentBlockId;
        }

        return false;
    }

    private static List<Block> CollectSubtree(Guid rootId, Dictionary<Guid, Block> blocksById)
    {
        var collected = new List<Block>();
        var visited = new HashSet<Guid>();
        var queue = new Queue<Guid>();
        queue.Enqueue(rootId);

        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            if (!visited.Add(id) || !blocksById.TryGetValue(id, out var current))
            {
                continue;
            }

            collected.Add(current);
            foreach (var child in blocksById.Values)
            {
                if (child.ParentBlockId == id)
                {
                    queue.Enqueue(child.Id);
                }
            }
        }

        return collected;
    }
}
