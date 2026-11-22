using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeRefreshTokenService : IRefreshTokenService
{
    public List<Guid> IssuedFor { get; } = [];

    public List<string> Revoked { get; } = [];

    public RefreshTokenConsumption ConsumeResult { get; set; } = new(null);

    public Task<IssuedRefreshToken> IssueAsync(Guid userId, CancellationToken cancellationToken)
    {
        IssuedFor.Add(userId);

        return Task.FromResult(new IssuedRefreshToken(
            $"refresh-{IssuedFor.Count}",
            DateTimeOffset.UnixEpoch.AddDays(30)));
    }

    public Task<RefreshTokenConsumption> ConsumeAsync(string token, CancellationToken cancellationToken)
        => Task.FromResult(ConsumeResult);

    public Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        Revoked.Add(token);
        return Task.CompletedTask;
    }

    public Task RevokeAllForUserAsync(Guid userId, CancellationToken cancellationToken)
        => Task.CompletedTask;
}
