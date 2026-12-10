using SharpNote.Application.Common;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.Shared;

internal static class PageHierarchy
{
    public static int DepthOf(Guid pageId, IReadOnlyDictionary<Guid, Page> byId) =>
        TreeHierarchy.DepthOf(pageId, byId, page => page.ParentId);

    public static bool IsDescendant(Guid ancestorId, Guid candidateId, IReadOnlyDictionary<Guid, Page> byId) =>
        TreeHierarchy.IsDescendant(ancestorId, candidateId, byId, page => page.ParentId);

    public static int SubtreeHeight(Guid rootId, IReadOnlyList<Page> pages) =>
        TreeHierarchy.SubtreeHeight(rootId, pages, page => page.Id, page => page.ParentId);

    public static IReadOnlyList<Page> CollectSubtree(Page root, IReadOnlyList<Page> pages) =>
        TreeHierarchy.CollectSubtree(root, pages, page => page.Id, page => page.ParentId);

    public static IReadOnlyList<PageTreeNodeResponse> BuildTree(IReadOnlyList<Page> pages)
    {
        var activeIds = pages.Select(page => page.Id).ToHashSet();
        var childrenByParent = pages
            .Where(page => page.ParentId is { } parentId && activeIds.Contains(parentId))
            .ToLookup(page => page.ParentId!.Value);
        var roots = pages.Where(page => page.ParentId is not { } parentId || !activeIds.Contains(parentId));

        return roots.Select(root => ToNode(root, childrenByParent)).ToList();
    }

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
