namespace SharpNote.Application.Auth.Abstractions;

public interface IRefreshTokenHasher
{
    (string Plaintext, string Hash) Generate();

    string? TryComputeHash(string token);
}
