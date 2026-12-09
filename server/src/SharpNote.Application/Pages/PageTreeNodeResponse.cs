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
);
