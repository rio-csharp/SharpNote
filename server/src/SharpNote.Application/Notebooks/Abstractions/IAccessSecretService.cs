namespace SharpNote.Application.Notebooks.Abstractions;

/// <remarks>
/// Access codes are only ever handed out once: what is stored is the hash, and a presented code is
/// reduced to the same hash before it is looked up.
/// </remarks>
public interface IAccessSecretService
{
    IssuedAccessSecret IssueCode();

    string? HashPresentedCode(string? code);

    bool HashEquals(string? storedHash, string? candidateHash);
}

public sealed record IssuedAccessSecret(string Value, string Hash)
{
    public override string ToString() => $"IssuedAccessSecret(Value = ***, Hash = ***)";
}
