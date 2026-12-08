using System.Security.Cryptography;
using System.Text;

namespace SharpNote.Domain.Notebooks;

public sealed record AccessCode
{
    private const string Masked = "****-****-****-****";

    private readonly string _value;

    private AccessCode(string value) => _value = value;

    public static AccessCode Parse(string? value)
        => TryParse(value, out var accessCode)
            ? accessCode
            : throw new ArgumentException($"An access code must be {NotebookAccessCodeFormat.Length} characters from the access code alphabet.", nameof(value));

    public static bool TryParse(string? value, out AccessCode accessCode)
    {
        var normalized = NotebookAccessCodeFormat.Normalize(value);

        if (!NotebookAccessCodeFormat.IsWellFormed(normalized))
        {
            accessCode = null!;
            return false;
        }

        accessCode = new AccessCode(NotebookAccessCodeFormat.Format(normalized));
        return true;
    }

    public string Reveal() => _value;

    public bool Matches(string? presented)
        => TryParse(presented, out var candidate)
            && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(_value), Encoding.UTF8.GetBytes(candidate._value));

    public override string ToString() => Masked;
}
