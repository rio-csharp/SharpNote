namespace SharpNote.Application.Auth.Login;

public sealed record LoginResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAtUtc)
{
    public override string ToString() =>
        $"LoginResponse(AccessToken = ***, AccessTokenExpiresAtUtc = {AccessTokenExpiresAtUtc:O})";
}
