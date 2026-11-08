using Microsoft.AspNetCore.Identity;
using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Infrastructure.Auth;

internal sealed class PasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<object> _inner = new();

    public string Hash(string password) => _inner.HashPassword(null!, password);

    public bool Verify(string password, string passwordHash)
    {
        try
        {
            return _inner.VerifyHashedPassword(null!, passwordHash, password) != PasswordVerificationResult.Failed;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
