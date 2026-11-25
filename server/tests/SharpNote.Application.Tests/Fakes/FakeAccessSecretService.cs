using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Domain.Notebooks;
using System.Security.Cryptography;
using System.Text;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeAccessSecretService : IAccessSecretService
{
    public const string DefaultCode = "ABCD-EFGH-JKMN-PQRS";

    public string NextCode { get; set; } = DefaultCode;

    public List<string> IssuedCodes { get; } = [];

    public IssuedAccessSecret IssueCode()
    {
        IssuedCodes.Add(NextCode);

        return new IssuedAccessSecret(NextCode, Hash(NotebookAccessCodeFormat.Normalize(NextCode)));
    }

    public string? HashPresentedCode(string? code)
    {
        var normalized = NotebookAccessCodeFormat.Normalize(code);

        return NotebookAccessCodeFormat.IsWellFormed(normalized) ? Hash(normalized) : null;
    }

    public bool HashEquals(string? storedHash, string? candidateHash)
        => string.Equals(storedHash, candidateHash, StringComparison.Ordinal);

    public static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
