using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages;

public sealed record PageResponse(
    Guid Id,
    Guid NotebookId,
    Guid? ParentId,
    string Title,
    string? Icon,
    string Slug,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc
)
{
    public static PageResponse From(Page page) =>
        new(page.Id, page.NotebookId, page.ParentId, page.Title, page.Icon, page.Slug, page.CreatedAtUtc, page.UpdatedAtUtc);
}
