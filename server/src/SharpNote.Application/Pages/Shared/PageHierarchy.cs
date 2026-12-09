using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Shared;

internal static class PageHierarchy
{
    public static int DepthOf(Guid pageId, IReadOnlyDictionary<Guid, Page> byId)
    {
        var depth = 0;
        var visited = new HashSet<Guid>();
        Guid? current = pageId;

        while (current is { } id && visited.Add(id) && byId.TryGetValue(id, out var node))
        {
            depth++;
            current = node.ParentId;
        }

        return depth;
    }

    public static bool IsDescendant(Guid ancestorId, Guid candidateId, IReadOnlyDictionary<Guid, Page> byId)
    {
        var visited = new HashSet<Guid>();
        Guid? current = candidateId;

        while (current is { } id && visited.Add(id))
        {
            if (id == ancestorId)
            {
                return true;
            }

            current = byId.TryGetValue(id, out var node) ? node.ParentId : null;
        }

        return false;
    }

    public static int SubtreeHeight(Guid rootId, IReadOnlyList<Page> pages)
    {
        var childrenByParent = new Dictionary<Guid, List<Guid>>();
        foreach (var page in pages)
        {
            if (page.ParentId is { } parentId)
            {
                if (!childrenByParent.TryGetValue(parentId, out var children))
                {
                    children = [];
                    childrenByParent[parentId] = children;
                }

                children.Add(page.Id);
            }
        }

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
                foreach (var childId in children)
                {
                    stack.Push((childId, depth + 1));
                }
            }
        }

        return maxHeight;
    }
}
