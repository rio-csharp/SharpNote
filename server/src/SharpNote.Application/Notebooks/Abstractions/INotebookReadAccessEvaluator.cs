using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.Abstractions;

public interface INotebookReadAccessEvaluator
{
    Task<NotebookAccessKind?> EvaluateAsync(User? user, Notebook notebook, string? code, CancellationToken cancellationToken);
}
