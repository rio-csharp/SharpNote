using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages;

public sealed record PageResponse(
    Guid Id,
    Guid NotebookId,
    Guid? ParentId,
    string Kind,
    string Title,
    string Slug,
    string SortKey,
    bool IsArchived,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc
)
{
    public static PageResponse From(Page page) =>
        new(
            page.Id,
            page.NotebookId,
            page.ParentId,
            PageKindNames.ToName(page.Kind),
            page.Title,
            page.Slug,
            page.SortKey,
            page.IsArchived,
            page.CreatedAtUtc,
            page.UpdatedAtUtc
        );
}
