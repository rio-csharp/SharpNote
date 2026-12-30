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

        var workingSet = await LoadWorkingSetAsync(page.Id, command.Ops, cancellationToken);
        var results = new List<BlockOpResultResponse>(command.Ops.Count);
        var now = timeProvider.GetUtcNow();
        var hasChanges = false;

        foreach (var op in command.Ops)
        {
            var stepResult = op.Op switch
            {
                BlockOpNames.Insert => ExecuteInsert(page.Id, op, workingSet),
                BlockOpNames.Update => ExecuteUpdate(op, workingSet),
                BlockOpNames.Move => ExecuteMove(op, workingSet),
                BlockOpNames.Delete => ExecuteDelete(op, workingSet),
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

        if (workingSet.TotalBlockCount > Block.MaxBlocksPerPage)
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

    private async Task<BlockOpWorkingSet> LoadWorkingSetAsync(
        Guid pageId,
        IReadOnlyList<BlockOpRequest> ops,
        CancellationToken cancellationToken
    )
    {
        if (ops.All(op => op.Op == BlockOpNames.Update))
        {
            var ids = ops.Select(op => Guid.TryParse(op.BlockId, out var id) ? id : Guid.Empty).ToArray();
            var targets = await blockRepository.ListUpdateTargetsAsync(pageId, ids, cancellationToken);
            return BlockOpWorkingSet.ForUpdatesOnly(targets);
        }

        var existingBlocks = await blockRepository.ListByPageAsync(pageId, cancellationToken);
        return BlockOpWorkingSet.FromPageBlocks(existingBlocks);
    }

    private Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteInsert(
        Guid pageId,
        BlockOpRequest op,
        BlockOpWorkingSet workingSet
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

            if (workingSet.ContainsTempId(tempId))
            {
                return BlockErrors.DuplicateTempId(tempId);
            }
        }

        if (!BlockPayloadSerializer.TryNormalize(op.Type!, op.Content!.Value, out var normalized, out var payloadError))
        {
            return payloadError!;
        }

        var placement = workingSet.ResolvePlacement(op.ParentBlockId, op.AfterBlockId, excludeBlockId: null);
        if (!placement.IsSuccess)
        {
            return placement.Error;
        }

        var (parentId, insertIndex, siblings) = placement.Value!;
        if (parentId is { } resolvedParentId)
        {
            var parent = workingSet.GetBlock(resolvedParentId);
            if (!BlockTypes.CanHaveChildren(parent.Type))
            {
                return BlockErrors.ParentCannotHaveChildren(parent.Type);
            }

            if (workingSet.DepthOf(parent.Id) + 1 > Block.MaxDepth)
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

            if (workingSet.ContainsBlockId(parsedId))
            {
                return BlockErrors.VersionConflict;
            }

            requestedId = parsedId;
        }

        var sortKey = SortKeys.KeyForInsert(siblings, insertIndex);
        var block = Block.Create(pageId, parentId, op.Type!, normalized!.ContentJson, normalized.PlainText, sortKey, requestedId);

        workingSet.RegisterInsertedBlock(block, siblings, insertIndex, tempId);
        blockRepository.Add(block);

        return Result.Success((new BlockOpResultResponse(BlockOpNames.Insert, block.Id, tempId, block.Version), true));
    }

    private static Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteUpdate(BlockOpRequest op, BlockOpWorkingSet workingSet)
    {
        var target = workingSet.ResolveExistingBlock(op.BlockId!, BlockErrors.NotFound);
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
        if (!BlockTypes.CanHaveChildren(targetType) && workingSet.HasChildren(block.Id))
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

    private static Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteMove(BlockOpRequest op, BlockOpWorkingSet workingSet)
    {
        var target = workingSet.ResolveExistingBlock(op.BlockId!, BlockErrors.NotFound);
        if (!target.IsSuccess)
        {
            return target.Error;
        }

        var block = target.Value!;
        if (block.Version != op.BaseVersion!.Value)
        {
            return BlockErrors.VersionConflict;
        }

        var placement = workingSet.ResolvePlacement(op.ParentBlockId, op.AfterBlockId, excludeBlockId: block.Id);
        if (!placement.IsSuccess)
        {
            return placement.Error;
        }

        var (parentId, insertIndex, targetSiblings) = placement.Value!;
        if (parentId is { } resolvedParentId)
        {
            if (workingSet.IsDescendant(block.Id, resolvedParentId))
            {
                return BlockErrors.CycleDetected;
            }

            var parent = workingSet.GetBlock(resolvedParentId);
            if (!BlockTypes.CanHaveChildren(parent.Type))
            {
                return BlockErrors.ParentCannotHaveChildren(parent.Type);
            }

            var newSubtreeDepth = workingSet.DepthOf(parent.Id) + workingSet.SubtreeHeight(block.Id);
            if (newSubtreeDepth > Block.MaxDepth)
            {
                return BlockErrors.MaxDepthExceeded;
            }
        }

        var mutated = workingSet.MoveBlock(block, parentId, insertIndex, targetSiblings);
        return Result.Success((new BlockOpResultResponse(BlockOpNames.Move, block.Id, null, block.Version), mutated));
    }

    private Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteDelete(BlockOpRequest op, BlockOpWorkingSet workingSet)
    {
        var target = workingSet.ResolveExistingBlock(op.BlockId!, BlockErrors.NotFound);
        if (!target.IsSuccess)
        {
            return ExecuteAlreadyRemovedDelete(op, workingSet, target.Error!);
        }

        var block = target.Value!;
        if (block.Version != op.BaseVersion!.Value)
        {
            return BlockErrors.VersionConflict;
        }

        var toDelete = workingSet.CollectSubtree(block);
        if (!MatchesExpectedDescendants(toDelete, op.ExpectedDescendants))
        {
            return BlockErrors.VersionConflict;
        }

        workingSet.RemoveSubtree(toDelete);
        blockRepository.RemoveRange(toDelete);

        return Result.Success((new BlockOpResultResponse(BlockOpNames.Delete, block.Id, null, null), true));
    }

    private static Result<(BlockOpResultResponse Response, bool Mutated)> ExecuteAlreadyRemovedDelete(
        BlockOpRequest op,
        BlockOpWorkingSet workingSet,
        Error fallbackError
    )
    {
        if (!workingSet.TryResolveRemovedBlock(op.BlockId!, out var alreadyRemovedId, out var removedVersion))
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
                !workingSet.TryGetRemovedVersion(item.BlockId, out var removedDescVersion) || removedDescVersion != item.BaseVersion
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
}
