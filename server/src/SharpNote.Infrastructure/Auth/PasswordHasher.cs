using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Infrastructure.Auth;

internal sealed class PasswordHasher : IPasswordHasher
{
    private const int Pbkdf2Iterations = 210_000;

    private readonly PasswordHasher<object> _inner = new(Options.Create(new PasswordHasherOptions { IterationCount = Pbkdf2Iterations }));
    private readonly string _dummyHash;

    public PasswordHasher() => _dummyHash = _inner.HashPassword(null!, "DummyPassword");

    public string Hash(string password) => _inner.HashPassword(null!, password);

    public bool Verify(string password, string passwordHash, out bool needsRehash)
    {
        needsRehash = false;

        try
        {
            var result = _inner.VerifyHashedPassword(null!, passwordHash, password);
            if (result == PasswordVerificationResult.SuccessRehashNeeded)
            {
                needsRehash = true;
                return true;
            }

            return result == PasswordVerificationResult.Success;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public void VerifyDummy(string password) => _inner.VerifyHashedPassword(null!, _dummyHash, password);
}
