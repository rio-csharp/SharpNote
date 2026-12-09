using SharpNote.Application.Common;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.Abstractions;

/// <remarks>
/// Role-based authorization for authenticated notebook operations. For anonymous or multi-rule URL/public read
/// evaluation (owner, shared, public, access code), use <see cref="INotebookReadAccessEvaluator"/> instead.
/// </remarks>
public interface INotebookAccessResolver
{
    Task<Result<NotebookGrant>> RequireReadAsync(Guid notebookId, CancellationToken cancellationToken);

    /// <remarks>
    /// With <paramref name="lockForUpdate"/> enabled, the caller must start a transaction first and keep it open through the write.
    /// </remarks>
    Task<Result<NotebookGrant>> RequireWriteAsync(Guid notebookId, CancellationToken cancellationToken, bool lockForUpdate = false);

    /// <remarks>
    /// With <paramref name="lockForUpdate"/> enabled, the caller must start a transaction first and keep it open through the write.
    /// </remarks>
    Task<Result<NotebookGrant>> RequireManageAsync(Guid notebookId, CancellationToken cancellationToken, bool lockForUpdate = false);

    /// <remarks>
    /// With <paramref name="lockForUpdate"/> enabled, the caller must start a transaction first and keep it open through the write.
    /// </remarks>
    Task<Result<NotebookGrant>> RequireOwnerAsync(Guid notebookId, CancellationToken cancellationToken, bool lockForUpdate = false);
}
