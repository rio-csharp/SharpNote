namespace SharpNote.Application.Auth.Profile;

public sealed record UserProfileResponse(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    DateTimeOffset CreatedAtUtc);
