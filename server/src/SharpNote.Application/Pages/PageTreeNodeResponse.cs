namespace SharpNote.Application.Pages;

public sealed record PageTreeNodeResponse(
    Guid Id,
    Guid? ParentId,
    string Title,
    string? Icon,
    string Slug,
    IReadOnlyList<PageTreeNodeResponse> Children
);
