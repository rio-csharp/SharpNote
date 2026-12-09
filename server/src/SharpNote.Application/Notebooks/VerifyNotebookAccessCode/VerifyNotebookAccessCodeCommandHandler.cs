using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.VerifyNotebookAccessCode;

/// <remarks>
/// Wrong code, missing notebook, trashed notebook, a disabled code and a notebook without a code all
/// answer the same not-found: a caller learns nothing about notebooks it cannot read.
/// </remarks>
public sealed class VerifyNotebookAccessCodeCommandHandler(
    IUserRepository users,
    INotebookRepository notebooks,
    INotebookAccessRepository access,
    IAccessSecretService secrets
) : ICommandHandler<VerifyNotebookAccessCodeCommand, Result>
{
    public async Task<Result> Handle(VerifyNotebookAccessCodeCommand command, CancellationToken cancellationToken)
    {
        var owner = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(command.UserName), cancellationToken);
        if (owner is null)
        {
            return Result.Failure(NotebookErrors.NotFound);
        }

        var notebook = await notebooks.FindBySlugAsync(owner.Id, NotebookSlug.Normalize(command.Slug), cancellationToken);
        if (notebook is null || notebook.IsTrashed || notebook.Visibility != NotebookVisibility.Private)
        {
            return Result.Failure(NotebookErrors.NotFound);
        }

        var accessCode = await access.FindAccessCodeAsync(notebook.Id, cancellationToken);
        if (accessCode is null || !accessCode.Enabled)
        {
            return Result.Failure(NotebookErrors.NotFound);
        }

        if (!secrets.TryUnprotect(notebook.Id, accessCode.ProtectedCode, out var code) || !code.Matches(command.Code))
        {
            return Result.Failure(NotebookErrors.NotFound);
        }

        return Result.Success();
    }
}
