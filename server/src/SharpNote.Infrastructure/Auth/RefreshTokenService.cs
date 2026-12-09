using Microsoft.Extensions.Options;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Auth;

internal sealed class RefreshTokenService(
    IRefreshTokenStore store,
    IRefreshTokenHasher hasher,
    IOptions<AuthOptions> options,
    TimeProvider timeProvider
) : IRefreshTokenService
{
    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    public Task<IssuedRefreshToken> StartSessionAsync(Guid userId, CancellationToken cancellationToken) =>
        IssueTokenAsync(userId, familyId: null);

    public Task<IssuedRefreshToken> RotateSessionAsync(Guid userId, Guid familyId, CancellationToken cancellationToken) =>
        IssueTokenAsync(userId, familyId);

    public async Task<RefreshTokenConsumption> ConsumeAsync(string token, CancellationToken cancellationToken)
    {
        var hash = hasher.TryComputeHash(token);
        if (hash is null)
        {
            return new RefreshTokenConsumption(null);
        }

        var stored = await store.FindByHashAsync(hash, cancellationToken);
        if (stored is null)
        {
            return new RefreshTokenConsumption(null);
        }

        var nowUtc = timeProvider.GetUtcNow();

        if (nowUtc >= stored.ExpiresAtUtc)
        {
            return new RefreshTokenConsumption(null);
        }

        if (stored.RevokedReason is RefreshTokenRevocationReason.Rotated && stored.RevokedAtUtc is { } rotatedAtUtc)
        {
            if (nowUtc - rotatedAtUtc <= ReuseGrace)
            {
                return new RefreshTokenConsumption(null);
            }

            await store.RevokeFamilyAsync(stored.FamilyId, nowUtc, RefreshTokenRevocationReason.Compromised, cancellationToken);
            return new RefreshTokenConsumption(null, FamilyRevoked: true);
        }

        if (stored.RevokedAtUtc is not null)
        {
            return new RefreshTokenConsumption(null);
        }

        var consumed = await store.TryMarkRotatedAsync(hash, nowUtc, cancellationToken);
        return consumed ? new RefreshTokenConsumption(stored.UserId, stored.FamilyId) : new RefreshTokenConsumption(null);
    }

    public async Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        var hash = hasher.TryComputeHash(token);
        if (hash is null)
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var familyId = await store.FindActiveFamilyIdAsync(hash, nowUtc, cancellationToken);
        if (familyId is null)
        {
            return;
        }

        await store.RevokeFamilyAsync(familyId.Value, nowUtc, RefreshTokenRevocationReason.LoggedOut, cancellationToken);
    }

    private Task<IssuedRefreshToken> IssueTokenAsync(Guid userId, Guid? familyId)
    {
        var (plaintext, hash) = hasher.Generate();
        var nowUtc = timeProvider.GetUtcNow();
        var expiresAtUtc = nowUtc.AddDays(options.Value.RefreshTokenLifetimeDays);

        var token = familyId is { } id
            ? RefreshToken.CreateInFamily(userId, id, hash, nowUtc, expiresAtUtc)
            : RefreshToken.Create(userId, hash, nowUtc, expiresAtUtc);

        store.Add(token);

        return Task.FromResult(new IssuedRefreshToken(plaintext, expiresAtUtc));
    }
}
