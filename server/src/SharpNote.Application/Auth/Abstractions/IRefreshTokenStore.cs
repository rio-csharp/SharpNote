using SharpNote.Domain.Identity;

namespace SharpNote.Application.Auth.Abstractions;

public sealed record StoredRefreshToken(
    Guid UserId,
    Guid FamilyId,
    DateTimeOffset? RevokedAtUtc,
    RefreshTokenRevocationReason? RevokedReason,
    DateTimeOffset ExpiresAtUtc
);

public interface IRefreshTokenStore
{
    void Add(RefreshToken token);

    Task<StoredRefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task<Guid?> FindActiveFamilyIdAsync(string tokenHash, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<bool> TryMarkRotatedAsync(string tokenHash, DateTimeOffset nowUtc, CancellationToken cancellationToken);

    Task<int> RevokeFamilyAsync(
        Guid familyId,
        DateTimeOffset nowUtc,
        RefreshTokenRevocationReason reason,
        CancellationToken cancellationToken
    );
}
