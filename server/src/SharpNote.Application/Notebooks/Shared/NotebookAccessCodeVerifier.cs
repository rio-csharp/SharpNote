using Microsoft.Extensions.Logging;
using SharpNote.Application.Notebooks.Abstractions;

namespace SharpNote.Application.Notebooks.Shared;

internal sealed class NotebookAccessCodeVerifier(
    INotebookAccessRepository access,
    IAccessCodeProtector protector,
    ILogger<NotebookAccessCodeVerifier> logger
) : INotebookAccessCodeVerifier
{
    public async Task<bool> VerifyAsync(Guid notebookId, string? code, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return false;
        }

        var accessCode = await access.FindAccessCodeAsync(notebookId, cancellationToken);
        if (accessCode is null)
        {
            return false;
        }

        if (!protector.TryUnprotect(notebookId, accessCode.ProtectedCode, out var storedCode))
        {
            logger.LogWarning("Stored access code for notebook {NotebookId} could not be decrypted.", notebookId);
            return false;
        }

        return storedCode.Matches(code);
    }
}
