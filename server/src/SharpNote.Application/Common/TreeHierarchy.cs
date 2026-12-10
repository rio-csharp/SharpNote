namespace SharpNote.Application.Common;

internal static class TreeHierarchy
{
    public static int DepthOf<T>(Guid nodeId, IReadOnlyDictionary<Guid, T> byId, Func<T, Guid?> parentOf)
    {
        var depth = 0;
        var visited = new HashSet<Guid>();
        Guid? current = nodeId;

        while (current is { } id && visited.Add(id) && byId.TryGetValue(id, out var node))
        {
            depth++;
            current = parentOf(node);
        }

        return depth;
    }

    public static bool IsDescendant<T>(Guid ancestorId, Guid candidateId, IReadOnlyDictionary<Guid, T> byId, Func<T, Guid?> parentOf)
    {
        var visited = new HashSet<Guid>();
        Guid? current = candidateId;

        while (current is { } id && visited.Add(id))
        {
            if (id == ancestorId)
            {
                return true;
            }

            current = byId.TryGetValue(id, out var node) ? parentOf(node) : null;
        }

        return false;
    }

    public static int SubtreeHeight<T>(Guid rootId, IEnumerable<T> nodes, Func<T, Guid> idOf, Func<T, Guid?> parentOf)
    {
        var childrenByParent = GroupByParent(nodes, parentOf);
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

            foreach (var child in childrenByParent[id])
            {
                stack.Push((idOf(child), depth + 1));
            }
        }

        return maxHeight;
    }

    public static List<T> CollectSubtree<T>(T root, IEnumerable<T> nodes, Func<T, Guid> idOf, Func<T, Guid?> parentOf)
    {
        var childrenByParent = GroupByParent(nodes, parentOf);
        var result = new List<T>();
        var visited = new HashSet<Guid>();
        var queue = new Queue<T>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            var id = idOf(current);
            if (!visited.Add(id))
            {
                continue;
            }

            result.Add(current);

            foreach (var child in childrenByParent[id])
            {
                queue.Enqueue(child);
            }
        }

        return result;
    }

    public static ILookup<Guid, T> GroupByParent<T>(IEnumerable<T> nodes, Func<T, Guid?> parentOf) =>
        nodes.Where(node => parentOf(node).HasValue).ToLookup(node => parentOf(node)!.Value);
}
