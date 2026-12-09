using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Auth;

internal sealed class RefreshTokenService(SharpNoteDbContext dbContext, IOptions<AuthOptions> options, TimeProvider timeProvider)
    : IRefreshTokenService
{
    private const int TokenByteCount = 64;

    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    public Task<IssuedRefreshToken> StartSessionAsync(Guid userId, CancellationToken cancellationToken) =>
        IssueTokenAsync(userId, familyId: null);

    public Task<IssuedRefreshToken> RotateSessionAsync(Guid userId, Guid familyId, CancellationToken cancellationToken) =>
        IssueTokenAsync(userId, familyId);

    public async Task<RefreshTokenConsumption> ConsumeAsync(string token, CancellationToken cancellationToken)
    {
        var hash = TryComputeHash(token);
        if (hash is null)
        {
            return new RefreshTokenConsumption(null);
        }

        var stored = await dbContext
            .RefreshTokens.Where(candidate => candidate.TokenHash == hash)
            .Select(candidate => new
            {
                candidate.UserId,
                candidate.FamilyId,
                candidate.RevokedAtUtc,
                candidate.RevokedReason,
                candidate.ExpiresAtUtc,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (stored is null)
        {
            return new RefreshTokenConsumption(null);
        }

        var nowUtc = timeProvider.GetUtcNow();

        // A stale token is not evidence of replay: it must never revoke a family.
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

            await RevokeFamilyAsync(stored.FamilyId, nowUtc, cancellationToken);
            return new RefreshTokenConsumption(null, FamilyRevoked: true);
        }

        if (stored.RevokedAtUtc is not null)
        {
            return new RefreshTokenConsumption(null);
        }

        // Single-use rotation: the conditional UPDATE is the race judge, not the read above.
        var consumed = await dbContext
            .RefreshTokens.Where(candidate =>
                candidate.TokenHash == hash && candidate.RevokedAtUtc == null && candidate.ExpiresAtUtc > nowUtc
            )
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(candidate => candidate.RevokedAtUtc, nowUtc)
                        .SetProperty(candidate => candidate.RevokedReason, RefreshTokenRevocationReason.Rotated),
                cancellationToken
            );

        return consumed == 1 ? new RefreshTokenConsumption(stored.UserId, stored.FamilyId) : new RefreshTokenConsumption(null);
    }

    public async Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        var hash = TryComputeHash(token);
        if (hash is null)
        {
            return;
        }

        var nowUtc = timeProvider.GetUtcNow();
        var familyId = await dbContext
            .RefreshTokens.Where(candidate => candidate.TokenHash == hash && candidate.ExpiresAtUtc > nowUtc)
            .Select(candidate => (Guid?)candidate.FamilyId)
            .SingleOrDefaultAsync(cancellationToken);

        if (familyId is null)
        {
            return;
        }

        await dbContext
            .RefreshTokens.Where(candidate =>
                candidate.FamilyId == familyId.Value && candidate.RevokedAtUtc == null && candidate.ExpiresAtUtc > nowUtc
            )
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(candidate => candidate.RevokedAtUtc, nowUtc)
                        .SetProperty(candidate => candidate.RevokedReason, RefreshTokenRevocationReason.LoggedOut),
                cancellationToken
            );
    }

    public Task<int> DeleteExpiredAsync(DateTimeOffset nowUtc, int batchSize, CancellationToken cancellationToken) =>
        dbContext
            .RefreshTokens.Where(candidate => candidate.ExpiresAtUtc <= nowUtc)
            .OrderBy(candidate => candidate.ExpiresAtUtc)
            .Take(batchSize)
            .ExecuteDeleteAsync(cancellationToken);

    // A row inserted while this statement runs is not revoked. That window is accepted: the only
    // token it can spare belongs to the session that is rotating at that very moment.
    private Task<int> RevokeFamilyAsync(Guid familyId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
        dbContext
            .RefreshTokens.Where(candidate =>
                candidate.FamilyId == familyId && candidate.RevokedAtUtc == null && candidate.ExpiresAtUtc > nowUtc
            )
            .ExecuteUpdateAsync(
                update =>
                    update
                        .SetProperty(candidate => candidate.RevokedAtUtc, nowUtc)
                        .SetProperty(candidate => candidate.RevokedReason, RefreshTokenRevocationReason.Compromised),
                cancellationToken
            );

    private Task<IssuedRefreshToken> IssueTokenAsync(Guid userId, Guid? familyId)
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenByteCount);
        var nowUtc = timeProvider.GetUtcNow();
        var expiresAtUtc = nowUtc.AddDays(options.Value.RefreshTokenLifetimeDays);
        var hash = HashToken(bytes);

        var token = familyId is { } id
            ? RefreshToken.CreateInFamily(userId, id, hash, nowUtc, expiresAtUtc)
            : RefreshToken.Create(userId, hash, nowUtc, expiresAtUtc);

        // Staged only: the caller commits it together with the rest of the use case.
        dbContext.RefreshTokens.Add(token);

        return Task.FromResult(new IssuedRefreshToken(Base64Url.EncodeToString(bytes), expiresAtUtc));
    }

    // A fixed-size destination rejects malformed input by length as well as encoding.
    private static string? TryComputeHash(string token)
    {
        var bytes = new byte[TokenByteCount];
        var status = Base64Url.DecodeFromChars(token.AsSpan(), bytes, out _, out var written);

        if (status != OperationStatus.Done || written != TokenByteCount)
        {
            return null;
        }

        return HashToken(bytes);
    }

    private static string HashToken(byte[] tokenBytes) => Convert.ToHexString(SHA256.HashData(tokenBytes));
}
