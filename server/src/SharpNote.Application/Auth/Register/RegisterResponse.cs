namespace SharpNote.Application.Auth.Register;

public sealed record RegisterResponse(
    Guid Id,
    string UserName,
    string Email,
    string DisplayName,
    DateTimeOffset CreatedAtUtc);
