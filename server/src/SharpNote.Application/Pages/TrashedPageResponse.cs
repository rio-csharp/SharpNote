namespace SharpNote.Application.Pages;

public sealed record TrashedPageResponse(
    Guid Id,
    Guid NotebookId,
    string Title,
    string? Icon,
    string Slug,
    int DescendantCount,
    DateTimeOffset TrashedAtUtc
);
