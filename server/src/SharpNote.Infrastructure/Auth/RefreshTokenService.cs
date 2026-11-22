using System.Buffers;
using System.Buffers.Text;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Auth;

internal sealed class RefreshTokenService(SharpNoteDbContext dbContext, AuthOptions options)
    : IRefreshTokenService
{
    private const int TokenByteCount = 64;

    private static readonly TimeSpan ReuseGrace = TimeSpan.FromSeconds(30);

    public Task<IssuedRefreshToken> IssueAsync(Guid userId, CancellationToken cancellationToken)
    {
        var bytes = RandomNumberGenerator.GetBytes(TokenByteCount);
        var nowUtc = DateTimeOffset.UtcNow;
        var expiresAtUtc = nowUtc.AddDays(options.RefreshTokenLifetimeDays);

        // Staged only: the caller commits it together with the rest of the use case.
        dbContext.RefreshTokens.Add(RefreshToken.Create(userId, HashToken(bytes), nowUtc, expiresAtUtc));

        return Task.FromResult(new IssuedRefreshToken(Base64Url.EncodeToString(bytes), expiresAtUtc));
    }

    public async Task<RefreshTokenConsumption> ConsumeAsync(string token, CancellationToken cancellationToken)
    {
        var hash = TryComputeHash(token);
        if (hash is null)
        {
            return new RefreshTokenConsumption(null);
        }

        var stored = await dbContext
            .RefreshTokens
            .Where(candidate => candidate.TokenHash == hash)
            .Select(candidate => new { candidate.UserId, candidate.RevokedAtUtc })
            .SingleOrDefaultAsync(cancellationToken);

        if (stored is null)
        {
            return new RefreshTokenConsumption(null);
        }

        var nowUtc = DateTimeOffset.UtcNow;

        if (stored.RevokedAtUtc is { } revokedAtUtc && nowUtc - revokedAtUtc > ReuseGrace)
        {
            await RevokeAllForUserAsync(stored.UserId, cancellationToken);
            return new RefreshTokenConsumption(null, FamilyRevoked: true);
        }

        // Single-use rotation: the conditional UPDATE is the race judge, not the read above.
        var consumed = await dbContext
            .RefreshTokens
            .Where(candidate => candidate.TokenHash == hash
                && candidate.RevokedAtUtc == null
                && candidate.ExpiresAtUtc > nowUtc)
            .ExecuteUpdateAsync(
                update => update.SetProperty(candidate => candidate.RevokedAtUtc, nowUtc),
                cancellationToken);

        return new RefreshTokenConsumption(consumed == 1 ? stored.UserId : null);
    }

    public async Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        var hash = TryComputeHash(token);
        if (hash is null)
        {
            return;
        }

        var stored = await dbContext.RefreshTokens
            .FirstOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken);

        if (stored is not null && stored.IsActive(DateTimeOffset.UtcNow))
        {
            stored.Revoke(DateTimeOffset.UtcNow);
        }
    }

    public async Task RevokeAllForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        var nowUtc = DateTimeOffset.UtcNow;

        var activeTokens = await dbContext.RefreshTokens
            .Where(candidate => candidate.UserId == userId && candidate.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var token in activeTokens)
        {
            token.Revoke(nowUtc);
        }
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
