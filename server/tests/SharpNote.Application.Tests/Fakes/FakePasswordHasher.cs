using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakePasswordHasher : IPasswordHasher
{
    public string Hash(string password) => $"hashed:{password}";

    public bool Verify(string password, string passwordHash, out bool needsRehash)
    {
        if (passwordHash == $"legacy:{password}")
        {
            needsRehash = true;
            return true;
        }

        needsRehash = false;
        return passwordHash == $"hashed:{password}";
    }

    public void VerifyDummy(string password) { }
}
