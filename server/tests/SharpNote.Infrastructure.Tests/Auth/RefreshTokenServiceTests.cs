using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Auth;

public class RefreshTokenServiceTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
    private static readonly SessionPolicy FirstPartyPolicy = new(SessionType.FirstParty, TimeSpan.FromDays(30), TimeSpan.FromSeconds(30));
    private static readonly SessionPolicy OAuthPolicy = new(SessionType.OAuth, TimeSpan.FromDays(30), ReuseGrace: null);

    [Fact]
    public async Task Normal_rotation_marks_old_token_rotated_and_issues_new_token_in_same_session()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, sessionId, firstToken) = await StartSessionAsync(clock, FirstPartyPolicy);

        clock.Advance(TimeSpan.FromDays(20));
        var rotation = await RotateAsync(clock, firstToken, FirstPartyPolicy);

        Assert.Equal(SessionRotationStatus.Rotated, rotation.Status);
        Assert.Equal(sessionId, rotation.SessionId);
        Assert.NotNull(rotation.RefreshToken);

        var rows = await LoadSessionTokensAsync(sessionId);
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, row => row.RevokedReason == RefreshTokenRevocationReason.Rotated);
        Assert.Single(rows, row => row.RevokedAtUtc is null);

        await using var context = database.CreateContext();
        var session = await context.UserSessions.AsNoTracking().SingleAsync(s => s.Id == sessionId);
        Assert.Equal(BaseTime.AddDays(20), session.LastRefreshedAtUtc);
        Assert.Equal(BaseTime.AddDays(50), session.ExpiresAtUtc);
    }

    [Fact]
    public async Task Replaying_a_rotated_first_party_token_within_grace_rejects_without_revoking_session()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, sessionId, firstToken) = await StartSessionAsync(clock, FirstPartyPolicy);
        var firstRotation = await RotateAsync(clock, firstToken, FirstPartyPolicy);

        clock.Advance(TimeSpan.FromSeconds(5));
        var replay = await RotateAsync(clock, firstToken, FirstPartyPolicy);

        Assert.Equal(SessionRotationStatus.Invalid, replay.Status);
        Assert.Null(replay.RefreshToken);

        var rows = await LoadSessionTokensAsync(sessionId);
        Assert.Single(rows, row => row.RevokedAtUtc is null);

        var secondRotation = await RotateAsync(clock, firstRotation.RefreshToken!.Value, FirstPartyPolicy);
        Assert.Equal(SessionRotationStatus.Rotated, secondRotation.Status);
    }

    [Fact]
    public async Task Replaying_a_rotated_first_party_token_after_grace_revokes_session()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, sessionId, firstToken) = await StartSessionAsync(clock, FirstPartyPolicy);
        var firstRotation = await RotateAsync(clock, firstToken, FirstPartyPolicy);

        clock.Advance(TimeSpan.FromSeconds(31));
        var replay = await RotateAsync(clock, firstToken, FirstPartyPolicy);

        Assert.Equal(SessionRotationStatus.ReusedRevoked, replay.Status);

        var rows = await LoadSessionTokensAsync(sessionId);
        Assert.DoesNotContain(rows, row => row.RevokedAtUtc is null);
        Assert.Contains(rows, row => row.RevokedReason == RefreshTokenRevocationReason.Compromised);

        var after = await RotateAsync(clock, firstRotation.RefreshToken!.Value, FirstPartyPolicy);
        Assert.Equal(SessionRotationStatus.Invalid, after.Status);
    }

    [Fact]
    public async Task Replaying_a_rotated_oauth_token_immediately_revokes_session_without_grace()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, sessionId, firstToken) = await StartSessionAsync(clock, OAuthPolicy);
        var firstRotation = await RotateAsync(clock, firstToken, OAuthPolicy);

        clock.Advance(TimeSpan.FromSeconds(1));
        var replay = await RotateAsync(clock, firstToken, OAuthPolicy);

        Assert.Equal(SessionRotationStatus.ReusedRevoked, replay.Status);

        var rows = await LoadSessionTokensAsync(sessionId);
        Assert.DoesNotContain(rows, row => row.RevokedAtUtc is null);
        var after = await RotateAsync(clock, firstRotation.RefreshToken!.Value, OAuthPolicy);
        Assert.Equal(SessionRotationStatus.Invalid, after.Status);
    }

    [Fact]
    public async Task Submitting_a_refresh_token_to_the_wrong_session_type_is_rejected_without_revoking()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, sessionId, firstPartyToken) = await StartSessionAsync(clock, FirstPartyPolicy);

        var wrongTypeRotate = await RotateAsync(clock, firstPartyToken, OAuthPolicy);
        Assert.Equal(SessionRotationStatus.Invalid, wrongTypeRotate.Status);

        await using var context = database.CreateContext();
        var service = CreateService(context, clock);
        var revokedWrongType = await service.RevokeByRefreshTokenAsync(
            firstPartyToken,
            SessionType.OAuth,
            SessionRevocationReason.GrantRevoked,
            RefreshTokenRevocationReason.GrantRevoked,
            CancellationToken.None
        );
        Assert.False(revokedWrongType);

        var session = await context.UserSessions.AsNoTracking().SingleAsync(s => s.Id == sessionId);
        Assert.Null(session.RevokedAtUtc);
    }

    [Fact]
    public async Task Concurrent_rotations_of_an_active_token_allow_only_one_winner()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (userId, sessionId, firstToken) = await StartSessionAsync(clock, FirstPartyPolicy);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var ready = new ManualResetEventSlim(false);

        async Task<SessionRotationResult> AttemptAsync()
        {
            await Task.Yield();
            ready.Wait(cts.Token);
            return await RotateAsync(clock, firstToken, FirstPartyPolicy, cts.Token);
        }

        var taskA = AttemptAsync();
        var taskB = AttemptAsync();
        ready.Set();

        var results = await Task.WhenAll(taskA, taskB);

        Assert.Equal(1, results.Count(result => result.Status == SessionRotationStatus.Rotated && result.UserId == userId));
        Assert.Equal(1, results.Count(result => result.Status == SessionRotationStatus.Invalid));

        var rows = await LoadSessionTokensAsync(sessionId);
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, row => row.RevokedReason == RefreshTokenRevocationReason.Rotated);
        Assert.Single(rows, row => row.RevokedAtUtc is null);
    }

    private async Task<(Guid UserId, Guid SessionId, string RefreshToken)> StartSessionAsync(
        MutableTimeProvider clock,
        SessionPolicy policy
    )
    {
        database.SkipIfUnavailable();

        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var user = User.Create($"u_{suffix}", $"u_{suffix}@example.com", "Test User", "hash", clock.GetUtcNow());

        await using var context = database.CreateContext();
        context.Users.Add(user);

        var service = CreateService(context, clock);
        var started = service.StartSession(user.Id, policy);
        await context.SaveChangesAsync();

        return (user.Id, started.SessionId, started.RefreshToken.Value);
    }

    private async Task<SessionRotationResult> RotateAsync(
        MutableTimeProvider clock,
        string refreshToken,
        SessionPolicy policy,
        CancellationToken cancellationToken = default
    )
    {
        await using var context = database.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var service = CreateService(context, clock);
        var result = await service.RotateAsync(refreshToken, policy, cancellationToken);

        if (result.Status == SessionRotationStatus.Rotated)
        {
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        else if (result.Status == SessionRotationStatus.ReusedRevoked)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    private async Task<List<RefreshToken>> LoadSessionTokensAsync(Guid sessionId)
    {
        await using var context = database.CreateContext();
        return await context
            .RefreshTokens.AsNoTracking()
            .Where(token => token.SessionId == sessionId)
            .OrderBy(token => token.CreatedAtUtc)
            .ToListAsync();
    }

    private static SessionService CreateService(SharpNoteDbContext context, TimeProvider timeProvider) =>
        new(
            new SessionStore(context),
            new RefreshTokenHasher(),
            new UnitOfWork(context, new PostgreSqlDbExceptionTranslator()),
            timeProvider
        );

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan amount) => now += amount;
    }
}
