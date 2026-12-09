namespace SharpNote.Application.Auth.Abstractions;

public interface IPasswordHasher
{
    string Hash(string password);

    bool Verify(string password, string passwordHash, out bool needsRehash);

    void VerifyDummy(string password);
}
