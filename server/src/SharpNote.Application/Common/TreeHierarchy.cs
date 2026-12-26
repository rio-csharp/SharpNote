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
}
