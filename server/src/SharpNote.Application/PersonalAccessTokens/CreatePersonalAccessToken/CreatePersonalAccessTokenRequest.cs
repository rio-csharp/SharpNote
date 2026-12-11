namespace SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;

public sealed record CreatePersonalAccessTokenRequest(string Name, string Scope, DateTimeOffset? ExpiresAtUtc = null);
