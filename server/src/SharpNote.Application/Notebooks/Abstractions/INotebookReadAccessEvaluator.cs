using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public readonly record struct NotebookReadAccess(NotebookAccessKind Kind, NotebookRole? Role);

public interface INotebookReadAccessRule
{
    Task<NotebookReadAccess?> EvaluateAsync(User? user, Notebook notebook, string? code, CancellationToken cancellationToken);
}

/// <remarks>
/// Evaluates read access for both authenticated and anonymous callers across all read rules
/// (owner, shared, public, access code). For authenticated role-based authorization, use <see cref="INotebookAccessResolver"/>.
/// </remarks>
public interface INotebookReadAccessEvaluator
{
    Task<NotebookReadAccess?> EvaluateAsync(User? user, Notebook notebook, string? code, CancellationToken cancellationToken);
}
