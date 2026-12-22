using SharpNote.Application.Common;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.Abstractions;

public interface INotebookAccessResolver
{
    Task<Result<NotebookGrant>> RequireReadAsync(Guid notebookId, CancellationToken cancellationToken);

    /// <remarks>
    /// With <paramref name="lockForUpdate"/> enabled, the caller must start a transaction first and keep it open through the write.
    /// </remarks>
    Task<Result<NotebookGrant>> RequireOwnerAsync(Guid notebookId, CancellationToken cancellationToken, bool lockForUpdate = false);
}
