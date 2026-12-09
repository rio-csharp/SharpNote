using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.VerifyNotebookAccessCode;

public sealed class VerifyNotebookAccessCodeCommandHandler(
    IUserRepository users,
    INotebookReadStore notebookReadStore,
    INotebookAccessCodeVerifier verifier
) : ICommandHandler<VerifyNotebookAccessCodeCommand, Result>
{
    public async Task<Result> Handle(VerifyNotebookAccessCodeCommand command, CancellationToken cancellationToken)
    {
        var owner = await users.FindByUserNameAsync(AuthInput.NormalizeIdentifier(command.UserName), cancellationToken);
        if (owner is null)
        {
            return NotebookErrors.NotFound;
        }

        var notebook = await notebookReadStore.FindBySlugAsync(owner.Id, NotebookSlug.Normalize(command.Slug), cancellationToken);
        if (notebook is null || notebook.IsTrashed || !notebook.SupportsAccessCode)
        {
            return NotebookErrors.NotFound;
        }

        return await verifier.VerifyAsync(notebook.Id, command.Code, cancellationToken) ? Result.Success() : NotebookErrors.NotFound;
    }
}
