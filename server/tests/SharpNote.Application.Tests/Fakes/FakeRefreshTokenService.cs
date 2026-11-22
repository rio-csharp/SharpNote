using SharpNote.Application.Auth.Abstractions;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeRefreshTokenService : IRefreshTokenService
{
    public List<Guid> IssuedFor { get; } = [];

    public List<Guid?> IssuedFamilies { get; } = [];

    public List<string> Revoked { get; } = [];

    public RefreshTokenConsumption ConsumeResult { get; set; } = new(null);

    public Task<IssuedRefreshToken> StartSessionAsync(Guid userId, CancellationToken cancellationToken)
        => Issue(userId, familyId: null);

    public Task<IssuedRefreshToken> RotateSessionAsync(Guid userId, Guid familyId, CancellationToken cancellationToken)
        => Issue(userId, familyId);

    public Task<RefreshTokenConsumption> ConsumeAsync(string token, CancellationToken cancellationToken)
        => Task.FromResult(ConsumeResult);

    public Task RevokeAsync(string token, CancellationToken cancellationToken)
    {
        Revoked.Add(token);
        return Task.CompletedTask;
    }

    private Task<IssuedRefreshToken> Issue(Guid userId, Guid? familyId)
    {
        IssuedFor.Add(userId);
        IssuedFamilies.Add(familyId);

        return Task.FromResult(new IssuedRefreshToken(
            $"refresh-{IssuedFor.Count}",
            DateTimeOffset.UnixEpoch.AddDays(30)));
    }
}
