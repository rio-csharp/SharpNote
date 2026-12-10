using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Shared;

internal sealed class NotebookReadAccessEvaluator(INotebookShareReadStore shares, INotebookAccessCodeVerifier codes)
    : INotebookReadAccessEvaluator
{
    public async Task<NotebookReadAccess?> EvaluateAsync(User? user, Notebook notebook, string? code, CancellationToken cancellationToken)
    {
        if (notebook.IsTrashed)
        {
            return null;
        }

        if (user is not null)
        {
            if (user.Id == notebook.OwnerId)
            {
                return new NotebookReadAccess(NotebookAccessKind.Owner, NotebookRole.Manage);
            }

            if (await shares.FindRoleAsync(notebook.Id, user.Id, cancellationToken) is { } role)
            {
                return new NotebookReadAccess(NotebookAccessKind.Shared, role);
            }
        }

        if (notebook.IsPubliclyReadable)
        {
            return new NotebookReadAccess(NotebookAccessKind.Public, null);
        }

        return notebook.SupportsAccessCode && await codes.VerifyAsync(notebook.Id, code, cancellationToken)
            ? new NotebookReadAccess(NotebookAccessKind.AccessCode, null)
            : null;
    }
}
