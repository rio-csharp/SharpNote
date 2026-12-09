namespace SharpNote.Application.Pages.CreatePage;

public sealed record CreatePageRequest(
    string Title,
    Guid? ParentId = null,
    string? Kind = null,
    string? Slug = null,
    Guid? AfterPageId = null
);
