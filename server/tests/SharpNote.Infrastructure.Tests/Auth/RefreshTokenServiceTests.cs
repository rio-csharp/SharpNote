using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Auth;

public class RefreshTokenServiceTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Normal_rotation_marks_old_token_rotated_and_issues_new_token_in_same_family()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (userId, firstToken) = await StartSessionAsync(clock);

        var (consumption, secondToken) = await RotateAsync(clock, firstToken);

        Assert.Equal(userId, consumption.UserId);
        Assert.NotNull(consumption.FamilyId);
        Assert.NotNull(secondToken);

        var rows = await LoadFamilyAsync(consumption.FamilyId.Value);
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, row => row.RevokedReason == RefreshTokenRevocationReason.Rotated);
        Assert.Single(rows, row => row.RevokedAtUtc is null);
    }

    [Fact]
    public async Task Replaying_a_rotated_token_within_grace_rejects_without_revoking_the_family()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (userId, firstToken) = await StartSessionAsync(clock);
        var (firstConsumption, secondToken) = await RotateAsync(clock, firstToken);

        clock.Advance(TimeSpan.FromSeconds(5));
        var (replayConsumption, thirdToken) = await RotateAsync(clock, firstToken);

        Assert.Null(replayConsumption.UserId);
        Assert.False(replayConsumption.FamilyRevoked);
        Assert.Null(thirdToken);

        var rows = await LoadFamilyAsync(firstConsumption.FamilyId!.Value);
        Assert.Single(rows, row => row.RevokedAtUtc is null);

        var (secondConsumption, _) = await RotateAsync(clock, secondToken!);
        Assert.Equal(userId, secondConsumption.UserId);
    }

    [Fact]
    public async Task Replaying_a_rotated_token_after_grace_revokes_the_family()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, firstToken) = await StartSessionAsync(clock);
        var (firstConsumption, secondToken) = await RotateAsync(clock, firstToken);

        clock.Advance(TimeSpan.FromSeconds(31));
        var (replayConsumption, _) = await RotateAsync(clock, firstToken);

        Assert.Null(replayConsumption.UserId);
        Assert.True(replayConsumption.FamilyRevoked);

        var rows = await LoadFamilyAsync(firstConsumption.FamilyId!.Value);
        Assert.DoesNotContain(rows, row => row.RevokedAtUtc is null);
        Assert.Contains(rows, row => row.RevokedReason == RefreshTokenRevocationReason.Compromised);

        var (secondConsumption, _) = await RotateAsync(clock, secondToken!);
        Assert.Null(secondConsumption.UserId);
    }

    [Fact]
    public async Task Replaying_a_rotated_token_within_grace_after_logout_does_not_resurrect_the_session()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, firstToken) = await StartSessionAsync(clock);
        var (firstConsumption, secondToken) = await RotateAsync(clock, firstToken);

        clock.Advance(TimeSpan.FromSeconds(2));
        await RevokeAsync(clock, secondToken!);

        clock.Advance(TimeSpan.FromSeconds(3));
        var (replayConsumption, thirdToken) = await RotateAsync(clock, firstToken);

        Assert.Null(replayConsumption.UserId);
        Assert.False(replayConsumption.FamilyRevoked);
        Assert.Null(thirdToken);

        var rows = await LoadFamilyAsync(firstConsumption.FamilyId!.Value);
        Assert.DoesNotContain(rows, row => row.RevokedAtUtc is null);
    }

    [Fact]
    public async Task Replaying_a_rotated_token_within_grace_after_compromise_does_not_resurrect_the_session()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, rootToken) = await StartSessionAsync(clock);
        var (rootConsumption, firstToken) = await RotateAsync(clock, rootToken);

        clock.Advance(TimeSpan.FromSeconds(40));
        var (_, secondToken) = await RotateAsync(clock, firstToken!);
        Assert.NotNull(secondToken);

        clock.Advance(TimeSpan.FromSeconds(2));
        var (compromiseConsumption, _) = await RotateAsync(clock, rootToken);
        Assert.True(compromiseConsumption.FamilyRevoked);

        var (replayConsumption, thirdToken) = await RotateAsync(clock, firstToken!);
        Assert.Null(replayConsumption.UserId);
        Assert.False(replayConsumption.FamilyRevoked);
        Assert.Null(thirdToken);

        var rows = await LoadFamilyAsync(rootConsumption.FamilyId!.Value);
        Assert.DoesNotContain(rows, row => row.RevokedAtUtc is null);
    }

    [Fact]
    public async Task An_expired_rotated_token_never_revokes_the_family()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (userId, firstToken) = await StartSessionAsync(clock);
        var (firstConsumption, secondToken) = await RotateAsync(clock, firstToken);

        // Rotate secondToken shortly before firstToken expires so a newer token outlives it.
        clock.Advance(TimeSpan.FromDays(29));
        var (_, thirdToken) = await RotateAsync(clock, secondToken!);

        clock.Advance(TimeSpan.FromDays(2));
        var (staleConsumption, _) = await RotateAsync(clock, firstToken);

        Assert.Null(staleConsumption.UserId);
        Assert.False(staleConsumption.FamilyRevoked);

        var rows = await LoadFamilyAsync(firstConsumption.FamilyId!.Value);
        Assert.Single(rows, row => row.RevokedAtUtc is null);

        var (thirdConsumption, _) = await RotateAsync(clock, thirdToken!);
        Assert.Equal(userId, thirdConsumption.UserId);
    }

    [Fact]
    public async Task Revoking_an_active_token_marks_it_logged_out_without_overwriting_a_rotated_token()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (_, firstToken) = await StartSessionAsync(clock);
        var (firstConsumption, secondToken) = await RotateAsync(clock, firstToken);

        clock.Advance(TimeSpan.FromSeconds(2));
        await RevokeAsync(clock, firstToken);
        await RevokeAsync(clock, secondToken!);

        var rows = await LoadFamilyAsync(firstConsumption.FamilyId!.Value);
        Assert.Single(rows, row => row.RevokedReason == RefreshTokenRevocationReason.Rotated);
        Assert.Single(rows, row => row.RevokedReason == RefreshTokenRevocationReason.LoggedOut);
    }

    [Fact]
    public async Task Concurrent_rotations_of_an_active_token_allow_only_one_winner()
    {
        var clock = new MutableTimeProvider(BaseTime);
        var (userId, firstToken) = await StartSessionAsync(clock);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        using var ready = new ManualResetEventSlim(false);

        async Task<(RefreshTokenConsumption Consumption, string? NextToken)> AttemptAsync()
        {
            await Task.Yield();
            ready.Wait(cts.Token);
            return await RotateAsync(clock, firstToken, cts.Token);
        }

        var taskA = AttemptAsync();
        var taskB = AttemptAsync();
        ready.Set();

        var results = await Task.WhenAll(taskA, taskB);

        Assert.Equal(1, results.Count(result => result.Consumption.UserId == userId));
        Assert.Equal(1, results.Count(result => result.Consumption.UserId is null));

        var winner = results.Single(result => result.Consumption.UserId == userId);
        var rows = await LoadFamilyAsync(winner.Consumption.FamilyId!.Value);
        Assert.Equal(2, rows.Count);
        Assert.Single(rows, row => row.RevokedReason == RefreshTokenRevocationReason.Rotated);
        Assert.Single(rows, row => row.RevokedAtUtc is null);
    }

    private async Task<(Guid UserId, string RefreshToken)> StartSessionAsync(MutableTimeProvider clock)
    {
        database.SkipIfUnavailable();

        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var user = User.Create($"u_{suffix}", $"u_{suffix}@example.com", "Test User", "hash", clock.GetUtcNow());

        await using var context = database.CreateContext();
        context.Users.Add(user);

        var service = CreateService(context, clock);
        var issued = await service.StartSessionAsync(user.Id, CancellationToken.None);
        await context.SaveChangesAsync();

        return (user.Id, issued.Value);
    }

    private async Task<(RefreshTokenConsumption Consumption, string? NextToken)> RotateAsync(
        MutableTimeProvider clock,
        string refreshToken,
        CancellationToken cancellationToken = default
    )
    {
        await using var context = database.CreateContext();
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var service = CreateService(context, clock);
        var consumption = await service.ConsumeAsync(refreshToken, cancellationToken);

        if (consumption.UserId is not { } userId || consumption.FamilyId is not { } familyId)
        {
            if (consumption.FamilyRevoked)
            {
                await context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }

            return (consumption, null);
        }

        var issued = await service.RotateSessionAsync(userId, familyId, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return (consumption, issued.Value);
    }

    private async Task RevokeAsync(MutableTimeProvider clock, string refreshToken)
    {
        await using var context = database.CreateContext();
        var service = CreateService(context, clock);
        await service.RevokeAsync(refreshToken, CancellationToken.None);
    }

    private async Task<List<RefreshToken>> LoadFamilyAsync(Guid familyId)
    {
        await using var context = database.CreateContext();
        return await context
            .RefreshTokens.AsNoTracking()
            .Where(token => token.FamilyId == familyId)
            .OrderBy(token => token.CreatedAtUtc)
            .ToListAsync();
    }

    private static RefreshTokenService CreateService(SharpNoteDbContext context, TimeProvider timeProvider) =>
        new(
            new RefreshTokenStore(context),
            new RefreshTokenHasher(),
            new RefreshTokenPolicy(Options.Create(new AuthOptions { RefreshTokenLifetimeDays = 30 })),
            timeProvider
        );

    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;

        public void Advance(TimeSpan amount) => now += amount;
    }
}
