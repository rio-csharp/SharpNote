using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Shared;

internal sealed class NotebookReadAccessEvaluator(INotebookShareReadStore shares, INotebookAccessCodeVerifier codes)
    : INotebookReadAccessEvaluator
{
    public async Task<NotebookAccessKind?> EvaluateAsync(User? user, Notebook notebook, string? code, CancellationToken cancellationToken)
    {
        if (notebook.IsTrashed)
        {
            return null;
        }

        if (user is not null && user.Id == notebook.OwnerId)
        {
            return NotebookAccessKind.Owner;
        }

        if (notebook.IsPubliclyReadable)
        {
            return NotebookAccessKind.Public;
        }

        if (user is not null && await shares.ExistsAsync(notebook.Id, user.Id, cancellationToken))
        {
            return NotebookAccessKind.Shared;
        }

        return notebook.SupportsAccessCode && await codes.VerifyAsync(notebook.Id, code, cancellationToken)
            ? NotebookAccessKind.AccessCode
            : null;
    }
}
