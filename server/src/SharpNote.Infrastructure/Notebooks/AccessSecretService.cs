using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;
using System.Security.Cryptography;
using System.Text;

namespace SharpNote.Infrastructure.Notebooks;

/// <summary>
/// Produces readable notebook access codes and reduces any presented code to the hash that is stored.
/// </summary>
internal sealed class AccessSecretService : IAccessSecretService
{
    public IssuedAccessSecret IssueCode()
    {
        var characters = new char[NotebookAccessCodeFormat.Length];

        for (var index = 0; index < characters.Length; index++)
        {
            characters[index] = NotebookAccessCodeFormat.Alphabet[RandomNumberGenerator.GetInt32(NotebookAccessCodeFormat.Alphabet.Length)];
        }

        var code = new string(characters);

        return new IssuedAccessSecret(NotebookAccessCodeFormat.Format(code), HashCode(code));
    }

    public string? HashPresentedCode(string? code)
    {
        var normalized = NotebookAccessCodeFormat.Normalize(code);

        return NotebookAccessCodeFormat.IsWellFormed(normalized) ? HashCode(normalized) : null;
    }

    public bool HashEquals(string? storedHash, string? candidateHash)
        => !string.IsNullOrEmpty(storedHash)
            && !string.IsNullOrEmpty(candidateHash)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(storedHash), Encoding.UTF8.GetBytes(candidateHash));

    private static string HashCode(string normalizedCode) => HashBytes(Encoding.UTF8.GetBytes(normalizedCode));

    private static string HashBytes(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
}
