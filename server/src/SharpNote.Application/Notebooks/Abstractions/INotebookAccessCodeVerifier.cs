namespace SharpNote.Application.Notebooks.Abstractions;

public interface INotebookAccessCodeVerifier
{
    Task<bool> VerifyAsync(Guid notebookId, string? code, CancellationToken cancellationToken);
}
