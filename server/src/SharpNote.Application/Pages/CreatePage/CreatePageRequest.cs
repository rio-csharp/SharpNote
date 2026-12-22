namespace SharpNote.Application.Pages.CreatePage;

public sealed record CreatePageRequest(
    string Title,
    Guid? ParentId = null,
    string? Icon = null,
    string? Slug = null,
    Guid? AfterPageId = null
);
