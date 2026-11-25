using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetNotebookByUrl;

/// <remarks>
/// The single read path by user name and slug: public, owner, account share and access code all end
/// here, so none of them can drift from the others. Every rejection is the same not-found, which
/// keeps a private notebook indistinguishable from one that does not exist.
/// </remarks>
public sealed class GetNotebookByUrlQueryHandler(ICurrentUserAccessor currentUser, IUserRepository users, INotebookRepository notebooks, INotebookShareRepository shares, INotebookAccessRepository access, IAccessSecretService secrets)
    : IQueryHandler<GetNotebookByUrlQuery, Result<NotebookReadResponse>>
{
    public async Task<Result<NotebookReadResponse>> Handle(GetNotebookByUrlQuery query, CancellationToken cancellationToken)
    {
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

        if (currentUser.UserId is { } actorId && actorId == owner.Id)
        {
            return Read(notebook, owner, NotebookAccessKind.Owner);
        }

        if (notebook.IsPubliclyReadable)
        {
            return Read(notebook, owner, NotebookAccessKind.Public);
        }

        if (currentUser.UserId is { } readerId && await shares.IsSharedWithAsync(notebook.Id, readerId, cancellationToken))
        {
            return Read(notebook, owner, NotebookAccessKind.Shared);
        }

        return await HoldsCodeAsync(notebook.Id, query.Code, cancellationToken)
            ? Read(notebook, owner, NotebookAccessKind.AccessCode)
            : Result.Failure<NotebookReadResponse>(NotebookErrors.NotFound);
    }

    private async Task<bool> HoldsCodeAsync(Guid notebookId, string? code, CancellationToken cancellationToken)
    {
        if (secrets.HashPresentedCode(code) is not { } hash)
        {
            return false;
        }

        var accessCode = await access.FindAccessCodeAsync(notebookId, cancellationToken);

        return accessCode is { Enabled: true } && secrets.HashEquals(accessCode.CodeHash, hash);
    }

    private static Result<NotebookReadResponse> Read(Notebook notebook, User owner, NotebookAccessKind access)
        => Result.Success(NotebookReadResponse.From(notebook, owner.UserName, owner.DisplayName, access));
}
