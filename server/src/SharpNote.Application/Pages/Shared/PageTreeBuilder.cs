using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Pages.Shared;

internal static class PageTreeBuilder
{
    public static IReadOnlyList<PageTreeNodeResponse> Build(IReadOnlyList<PageTreeItem> items)
    {
        if (items.Count == 0)
        {
            return [];
        }

        var byParent = items.ToLookup(item => item.ParentId);
        return BuildChildren(null, byParent);
    }

    private static IReadOnlyList<PageTreeNodeResponse> BuildChildren(Guid? parentId, ILookup<Guid?, PageTreeItem> byParent)
    {
        var list = new List<PageTreeNodeResponse>();
        foreach (var item in byParent[parentId])
        {
            list.Add(new PageTreeNodeResponse(item.Id, item.ParentId, item.Title, item.Icon, item.Slug, BuildChildren(item.Id, byParent)));
        }

        return list;
    }
}
