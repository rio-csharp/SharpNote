using System.Security.Cryptography;
using System.Text;

namespace SharpNote.Domain.Notebooks;

public sealed record AccessCode
{
    private const string Masked = "****-****-****-****";

    private readonly string _canonical;

    private AccessCode(string canonical) => _canonical = canonical;

    public static AccessCode Parse(string? value) =>
        TryParse(value, out var accessCode)
            ? accessCode
            : throw new ArgumentException(
                $"An access code must be {NotebookAccessCodeFormat.Length} characters from the access code alphabet.",
                nameof(value)
            );

    public static bool TryParse(string? value, out AccessCode accessCode)
    {
        var normalized = NotebookAccessCodeFormat.Normalize(value);

        if (!NotebookAccessCodeFormat.IsWellFormed(normalized))
        {
            accessCode = null!;
            return false;
        }

        accessCode = new AccessCode(normalized);
        return true;
    }

    public string Reveal() => NotebookAccessCodeFormat.Format(_canonical);

    public string RevealCanonical() => _canonical;

    public bool Matches(string? presented) => TryParse(presented, out var candidate) && Equals(candidate);

    public bool Equals(AccessCode? other) =>
        other is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(_canonical), Encoding.UTF8.GetBytes(other._canonical));

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(_canonical);

    public override string ToString() => Masked;
}
