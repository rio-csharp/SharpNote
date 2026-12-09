namespace SharpNote.Infrastructure.Auth;

internal interface IRefreshTokenHasher
{
    (string Plaintext, string Hash) Generate();

    string? TryComputeHash(string token);
}
