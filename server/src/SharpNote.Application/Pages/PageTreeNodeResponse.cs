using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages;

public sealed record PageTreeNodeResponse(
    Guid Id,
    Guid? ParentId,
    string Kind,
    string Title,
    string Slug,
    string SortKey,
    bool IsArchived,
    IReadOnlyList<PageTreeNodeResponse> Children
)
{
    public static IReadOnlyList<PageTreeNodeResponse> BuildTree(IReadOnlyList<Page> pages)
    {
        var activeIds = new HashSet<Guid>(pages.Count);
        foreach (var page in pages)
        {
            activeIds.Add(page.Id);
        }

        var byParent = new Dictionary<Guid, List<Page>>();
        var roots = new List<Page>();

        foreach (var page in pages)
        {
            if (page.ParentId is { } parentId && activeIds.Contains(parentId))
            {
                if (!byParent.TryGetValue(parentId, out var children))
                {
                    children = [];
                    byParent[parentId] = children;
                }

                children.Add(page);
            }
            else
            {
                roots.Add(page);
            }
        }

        return roots.Select(root => ToNode(root, byParent)).ToList();
    }

    private static PageTreeNodeResponse ToNode(Page page, Dictionary<Guid, List<Page>> byParent)
    {
        var children = byParent.TryGetValue(page.Id, out var childPages)
            ? childPages.Select(child => ToNode(child, byParent)).ToList()
            : (IReadOnlyList<PageTreeNodeResponse>)[];

        return new PageTreeNodeResponse(
            page.Id,
            page.ParentId,
            PageKindNames.ToName(page.Kind),
            page.Title,
            page.Slug,
            page.SortKey,
            page.IsArchived,
            children
        );
    }
}
