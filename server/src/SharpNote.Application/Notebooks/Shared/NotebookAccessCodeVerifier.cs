using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.Shared;

internal sealed class NotebookAccessCodeVerifier(INotebookAccessRepository access, IAccessCodeProtector protector)
    : INotebookAccessCodeVerifier
{
    public async Task<bool> VerifyAsync(Guid notebookId, string? code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var accessCode = await access.FindAccessCodeAsync(notebookId, cancellationToken);
        return accessCode is { Enabled: true }
            && protector.TryUnprotect(notebookId, accessCode.ProtectedCode, out var storedCode)
            && storedCode.Matches(code);
    }
}
