namespace SharpNote.Application.Auth.Abstractions;

/// <remarks>
/// <see cref="StartSessionAsync"/> and <see cref="RotateSessionAsync"/> only stage their change: the
/// caller must commit the unit of work. <see cref="ConsumeAsync"/> and <see cref="RevokeAsync"/>
/// apply their own changes directly.
/// </remarks>
public interface IRefreshTokenService
{
    Task<IssuedRefreshToken> StartSessionAsync(Guid userId, CancellationToken cancellationToken);

    Task<IssuedRefreshToken> RotateSessionAsync(Guid userId, Guid familyId, CancellationToken cancellationToken);

    Task<RefreshTokenConsumption> ConsumeAsync(string token, CancellationToken cancellationToken);

    Task RevokeAsync(string token, CancellationToken cancellationToken);
}

public sealed record IssuedRefreshToken(string Value, DateTimeOffset ExpiresAtUtc)
{
    public override string ToString()
        => $"IssuedRefreshToken(Value = ***, ExpiresAtUtc = {ExpiresAtUtc:O})";
}

public sealed record RefreshTokenConsumption(Guid? UserId, Guid? FamilyId = null, bool FamilyRevoked = false);
