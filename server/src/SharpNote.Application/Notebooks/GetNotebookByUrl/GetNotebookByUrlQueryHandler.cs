using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetNotebookByUrl;

public sealed class GetNotebookByUrlQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookShareRepository shares,
    INotebookAccessRepository access,
    IAccessSecretService secrets
) : IQueryHandler<GetNotebookByUrlQuery, Result<NotebookReadResponse>>
{
    public async Task<Result<NotebookReadResponse>> Handle(GetNotebookByUrlQuery query, CancellationToken cancellationToken)
    {
        User? authenticatedUser = null;
        if (currentUser.UserId is not null)
        {
            var actor = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
            if (!actor.IsSuccess)
            {
                return Result.Failure<NotebookReadResponse>(actor.Error!);
            }

            authenticatedUser = actor.Value!;
        }

        var owner = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(query.UserName), cancellationToken);
        if (owner is null)
        {
            return Result.Failure<NotebookReadResponse>(NotebookErrors.NotFound);
        }

        var notebook = await notebooks.FindBySlugAsync(owner.Id, NotebookSlug.Normalize(query.Slug), cancellationToken);
        if (notebook is null || notebook.IsTrashed)
        {
            return Result.Failure<NotebookReadResponse>(NotebookErrors.NotFound);
        }

        if (authenticatedUser is not null && authenticatedUser.Id == owner.Id)
        {
            return Read(notebook, owner, NotebookAccessKind.Owner);
        }

        if (authenticatedUser is not null && await shares.IsSharedWithAsync(notebook.Id, authenticatedUser.Id, cancellationToken))
        {
            return Read(notebook, owner, NotebookAccessKind.Shared);
        }

        if (notebook.IsPubliclyReadable)
        {
            return Read(notebook, owner, NotebookAccessKind.Public);
        }

        return await HoldsCodeAsync(notebook.Id, query.Code, cancellationToken)
            ? Read(notebook, owner, NotebookAccessKind.AccessCode)
            : Result.Failure<NotebookReadResponse>(NotebookErrors.NotFound);
    }

    private async Task<bool> HoldsCodeAsync(Guid notebookId, string? presented, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(presented))
        {
            return false;
        }

        var accessCode = await access.FindAccessCodeAsync(notebookId, cancellationToken);

        return accessCode is { Enabled: true }
            && secrets.TryUnprotect(notebookId, accessCode.ProtectedCode, out var code)
            && code.Matches(presented);
    }

    private static Result<NotebookReadResponse> Read(Notebook notebook, User owner, NotebookAccessKind access) =>
        Result.Success(NotebookReadResponse.From(notebook, owner.UserName, owner.DisplayName, access));
}
