using System.Security.Cryptography;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Infrastructure.Notebooks;

internal sealed class AccessSecretService(AccessCodeProtector protector) : IAccessSecretService
{
    public AccessCode IssueCode()
    {
        var characters = new char[NotebookAccessCodeFormat.Length];

        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = NotebookAccessCodeFormat.Alphabet[RandomNumberGenerator.GetInt32(NotebookAccessCodeFormat.Alphabet.Length)];
        }

        return AccessCode.Parse(new string(characters));
    }

    public string Protect(Guid notebookId, AccessCode code) => protector.Protect(notebookId, code);

    public bool TryUnprotect(Guid notebookId, string protectedCode, out AccessCode code) =>
        protector.TryUnprotect(notebookId, protectedCode, out code);
}
