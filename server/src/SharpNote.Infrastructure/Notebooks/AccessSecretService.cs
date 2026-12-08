using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;
using System.Security.Cryptography;

namespace SharpNote.Infrastructure.Notebooks;

internal sealed class AccessSecretService : IAccessSecretService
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

}
