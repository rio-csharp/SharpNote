using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Application.Search.Abstractions;

namespace SharpNote.Application.Search;

public sealed class SearchNotesQueryHandler(
    ICurrentUserService currentUser,
    IPageAccessResolver pageAccessResolver,
    ISearchReadStore searchReadStore
) : IQueryHandler<SearchNotesQuery, Result<SearchNotesResponse>>
{
    public async Task<Result<SearchNotesResponse>> Handle(SearchNotesQuery query, CancellationToken cancellationToken)
    {
        var term = query.Query.Trim();
        IReadOnlyList<SearchHitData> hits;

        if (query.NotebookId is { } notebookId)
        {
            var access = await pageAccessResolver.RequireReadNotebookAsync(notebookId, query.Code, cancellationToken);
            if (!access.IsSuccess)
            {
                return access.Error;
            }

            hits = await searchReadStore.SearchNotebookAsync(notebookId, term, query.IncludeArchived, query.Limit, cancellationToken);
        }
        else
        {
            var actor = await currentUser.RequireAsync(cancellationToken);
            if (!actor.IsSuccess)
            {
                return actor.Error;
            }

            hits = await searchReadStore.SearchAccessibleAsync(
                actor.Value!.Id,
                term,
                query.IncludeArchived,
                query.Limit,
                cancellationToken
            );
        }

        var items = hits.Select(hit => new SearchNoteHitResponse(
                hit.NotebookId,
                hit.NotebookTitle,
                hit.NotebookSlug,
                hit.OwnerUserName,
                hit.PageId,
                hit.PageSlug,
                hit.PageTitle,
                PageKindNames.ToName(hit.PageKind),
                hit.IsArchived,
                hit.BlockId,
                hit.BlockType,
                SearchSnippet.Build(hit.MatchedText, term),
                hit.UpdatedAtUtc
            ))
            .ToList();

        return Result.Success(new SearchNotesResponse(items));
    }
}
