using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages;

public sealed record TrashedPageResponse(
    Guid Id,
    Guid NotebookId,
    Guid? ParentId,
    string Kind,
    string Title,
    string Slug,
    DateTimeOffset TrashedAtUtc
)
{
    public static TrashedPageResponse From(Page page) =>
        new(page.Id, page.NotebookId, page.ParentId, PageKindNames.ToName(page.Kind), page.Title, page.Slug, page.TrashedAtUtc!.Value);
}
