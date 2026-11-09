namespace SharpNote.Application.Auth.Abstractions;

public sealed record AccessToken(string Value, DateTimeOffset ExpiresAtUtc)
{
    public override string ToString() => $"AccessToken(Value = ***, ExpiresAtUtc = {ExpiresAtUtc:O})";
}
