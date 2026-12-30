using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Blocks.ApplyBlockOps;

internal sealed class BlockOpWorkingSet
{
    private readonly Dictionary<Guid, Block> _blocksById;
    private readonly Dictionary<Guid, List<Block>> _childrenByParent;
    private readonly Dictionary<Guid, long> _removedVersions = [];
    private readonly Dictionary<string, Guid> _tempIdMap = new(StringComparer.Ordinal);
    private readonly Func<Guid, bool> _hasChildren;
    private readonly int? _unchangedPageBlockCount;

    private BlockOpWorkingSet(
        Dictionary<Guid, Block> blocksById,
        Dictionary<Guid, List<Block>> childrenByParent,
        Func<Guid, bool> hasChildren,
        int? unchangedPageBlockCount
    )
    {
        _blocksById = blocksById;
        _childrenByParent = childrenByParent;
        _hasChildren = hasChildren;
        _unchangedPageBlockCount = unchangedPageBlockCount;
    }

    public int TotalBlockCount => _unchangedPageBlockCount ?? _blocksById.Count;

    public static BlockOpWorkingSet FromPageBlocks(IReadOnlyList<Block> existingBlocks)
    {
        var blocksById = existingBlocks.ToDictionary(block => block.Id);
        var childrenByParent = BuildChildrenMap(existingBlocks);
        return new BlockOpWorkingSet(
            blocksById,
            childrenByParent,
            id => childrenByParent.TryGetValue(id, out var children) && children.Count > 0,
            unchangedPageBlockCount: null
        );
    }

    public static BlockOpWorkingSet ForUpdatesOnly(IReadOnlyList<BlockUpdateTarget> targets)
    {
        var blocksById = targets.ToDictionary(target => target.Block.Id, target => target.Block);
        var parents = targets.Where(target => target.HasChildren).Select(target => target.Block.Id).ToHashSet();
        return new BlockOpWorkingSet(blocksById, [], parents.Contains, targets.FirstOrDefault()?.PageBlockCount);
    }

    public bool ContainsBlockId(Guid id) => _blocksById.ContainsKey(id);

    public bool ContainsTempId(string tempId) => _tempIdMap.ContainsKey(tempId);

    public bool HasChildren(Guid blockId) => _hasChildren(blockId);

    public Block GetBlock(Guid blockId) => _blocksById[blockId];

    public int DepthOf(Guid blockId) => TreeHierarchy.DepthOf(blockId, _blocksById, b => b.ParentBlockId);

    public bool IsDescendant(Guid ancestorId, Guid candidateId) =>
        TreeHierarchy.IsDescendant(ancestorId, candidateId, _blocksById, b => b.ParentBlockId);

    public Result<Block> ResolveExistingBlock(string rawId, Error notFoundError)
    {
        var trimmed = rawId.Trim();
        if (Guid.TryParse(trimmed, out var guid))
        {
            return _blocksById.TryGetValue(guid, out var found) ? Result.Success(found) : notFoundError;
        }

        if (_tempIdMap.TryGetValue(trimmed, out var mappedId))
        {
            return _blocksById.TryGetValue(mappedId, out var found) ? Result.Success(found) : notFoundError;
        }

        return BlockErrors.UnknownTempId(trimmed);
    }

    public bool TryResolveRemovedBlock(string rawId, out Guid blockId, out long version)
    {
        var trimmed = rawId.Trim();
        Guid? resolvedId =
            Guid.TryParse(trimmed, out var parsedId) ? parsedId
            : _tempIdMap.TryGetValue(trimmed, out var mappedId) ? mappedId
            : null;

        if (resolvedId is { } id && _removedVersions.TryGetValue(id, out version))
        {
            blockId = id;
            return true;
        }

        blockId = Guid.Empty;
        version = 0;
        return false;
    }

    public bool TryGetRemovedVersion(Guid blockId, out long version) => _removedVersions.TryGetValue(blockId, out version);

    public Result<(Guid? ParentId, int InsertIndex, List<Block> Siblings)> ResolvePlacement(
        string? rawParentId,
        string? rawAfterId,
        Guid? excludeBlockId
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
            var parentResult = ResolveExistingBlock(rawParentId, BlockErrors.ParentNotFound);
            if (!parentResult.IsSuccess)
            {
                return parentResult.Error;
            }

            parentId = parentResult.Value!.Id;
        }

        Block? afterBlock = null;
        if (rawAfterId is not null)
        {
            var afterResult = ResolveExistingBlock(rawAfterId, BlockErrors.AfterBlockNotFound);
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

        var parentSiblings = GetOrCreateChildren(_childrenByParent, parentId);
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

    public void RegisterInsertedBlock(Block block, List<Block> siblings, int insertIndex, string? tempId)
    {
        _blocksById[block.Id] = block;
        siblings.Insert(insertIndex, block);
        if (tempId is not null)
        {
            _tempIdMap[tempId] = block.Id;
        }
    }

    public bool MoveBlock(Block block, Guid? targetParentId, int insertIndex, List<Block> targetSiblings)
    {
        var oldSiblings = GetOrCreateChildren(_childrenByParent, block.ParentBlockId);
        var oldIndex = oldSiblings.IndexOf(block);
        if (targetParentId == block.ParentBlockId && oldIndex == insertIndex)
        {
            return false;
        }

        oldSiblings.RemoveAt(oldIndex);
        targetSiblings = targetParentId == block.ParentBlockId ? oldSiblings : GetOrCreateChildren(_childrenByParent, targetParentId);

        var sortKey = SortKeys.KeyForInsert(targetSiblings, insertIndex);
        var mutated = block.MoveTo(targetParentId, sortKey);
        targetSiblings.Insert(insertIndex, block);
        return mutated;
    }

    public void RemoveSubtree(IReadOnlyList<Block> subtree)
    {
        foreach (var item in subtree)
        {
            _blocksById.Remove(item.Id);
            _removedVersions[item.Id] = item.Version;
            if (_childrenByParent.TryGetValue(ParentKey(item.ParentBlockId), out var parentList))
            {
                parentList.Remove(item);
            }

            _childrenByParent.Remove(item.Id);
        }
    }

    public int SubtreeHeight(Guid rootId)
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

            if (_childrenByParent.TryGetValue(id, out var children))
            {
                foreach (var child in children)
                {
                    stack.Push((child.Id, depth + 1));
                }
            }
        }

        return maxHeight;
    }

    public List<Block> CollectSubtree(Block root)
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

            if (_childrenByParent.TryGetValue(current.Id, out var children))
            {
                foreach (var child in children)
                {
                    queue.Enqueue(child);
                }
            }
        }

        return result;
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
            list.Sort(Block.OrderComparer);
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
}
