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
        var childrenByParent = GroupByParent(pages);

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
                stack.Push((child.Id, depth + 1));
            }
        }

        return maxHeight;
    }

    public static IReadOnlyList<Page> CollectSubtree(Page root, IReadOnlyList<Page> pages)
    {
        var childrenByParent = GroupByParent(pages);
        var result = new List<Page>();
        var visited = new HashSet<Guid>();
        var queue = new Queue<Page>();
        queue.Enqueue(root);

        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!visited.Add(current.Id))
            {
                continue;
            }

            result.Add(current);

            foreach (var child in childrenByParent[current.Id])
            {
                queue.Enqueue(child);
            }
        }

        return result;
    }

    public static IReadOnlyList<PageTreeNodeResponse> BuildTree(IReadOnlyList<Page> pages)
    {
        var activeIds = pages.Select(page => page.Id).ToHashSet();
        var childrenByParent = pages
            .Where(page => page.ParentId is { } parentId && activeIds.Contains(parentId))
            .ToLookup(page => page.ParentId!.Value);
        var roots = pages.Where(page => page.ParentId is not { } parentId || !activeIds.Contains(parentId));

        return roots.Select(root => ToNode(root, childrenByParent)).ToList();
    }

    private static ILookup<Guid, Page> GroupByParent(IReadOnlyList<Page> pages) =>
        pages.Where(page => page.ParentId.HasValue).ToLookup(page => page.ParentId!.Value);

    private static PageTreeNodeResponse ToNode(Page page, ILookup<Guid, Page> childrenByParent) =>
        new(
            page.Id,
            page.ParentId,
            PageKindNames.ToName(page.Kind),
            page.Title,
            page.Slug,
            page.SortKey,
            page.IsArchived,
            childrenByParent[page.Id].Select(child => ToNode(child, childrenByParent)).ToList()
        );
}
