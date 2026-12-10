using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Search;

public sealed record SearchNoteHitResponse(
    Guid NotebookId,
    string NotebookTitle,
    string NotebookSlug,
    string OwnerUserName,
    Guid PageId,
    string PageSlug,
    string PageTitle,
    string PageKind,
    bool IsArchived,
    Guid? BlockId,
    string? BlockType,
    string Snippet,
    DateTimeOffset UpdatedAtUtc
);

public sealed record SearchNotesResponse(IReadOnlyList<SearchNoteHitResponse> Items);

public sealed record SearchNotesQuery(
    string Query,
    Guid? NotebookId = null,
    string? Code = null,
    bool IncludeArchived = false,
    int Limit = SearchNotesQuery.DefaultLimit
) : IQuery<Result<SearchNotesResponse>>
{
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;
    public const int MaxQueryLength = 200;
}
