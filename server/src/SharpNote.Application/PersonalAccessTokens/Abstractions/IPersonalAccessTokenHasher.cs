namespace SharpNote.Application.PersonalAccessTokens.Abstractions;

public interface IPersonalAccessTokenHasher
{
    (string Plaintext, string Prefix, string Hash) Generate();

    bool HasExpectedPrefix(string token);

    string? TryComputeHash(string token);
}
