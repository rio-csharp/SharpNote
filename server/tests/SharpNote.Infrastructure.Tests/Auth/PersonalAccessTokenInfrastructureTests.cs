using Microsoft.EntityFrameworkCore;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Auth;

public sealed class PersonalAccessTokenInfrastructureTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    [Fact]
    public void Hasher_generates_prefixed_token_and_recomputes_identical_hash()
    {
        var hasher = new PersonalAccessTokenHasher();

        var (plaintext, prefix, hash) = hasher.Generate();

        Assert.StartsWith(PersonalAccessTokenHasher.PrefixMarker, plaintext, StringComparison.Ordinal);
        Assert.StartsWith(prefix, plaintext, StringComparison.Ordinal);
        Assert.Equal(64, hash.Length);
        Assert.True(hasher.HasExpectedPrefix(plaintext));
        Assert.Equal(hash, hasher.TryComputeHash(plaintext));
        Assert.Null(hasher.TryComputeHash("not-a-pat"));
        Assert.Null(hasher.TryComputeHash("sn_pat_short"));
    }

    [Fact]
    public async Task Authenticator_validates_active_token_updates_last_used_and_rejects_deleted_or_expired()
    {
        database.SkipIfUnavailable();
        var hasher = new PersonalAccessTokenHasher();
        var now = DateTimeOffset.UtcNow;
        var user = User.Create($"pat_{Guid.CreateVersion7():N}"[..16], $"{Guid.CreateVersion7():N}@example.com", "PAT User", "hash", now);

        var (activePlaintext, activePrefix, activeHash) = hasher.Generate();
        var activeToken = PersonalAccessToken.Create(
            user.Id,
            "Claude Code",
            activePrefix,
            activeHash,
            PersonalAccessTokenScope.Write,
            now.AddMinutes(-10),
            now.AddDays(7)
        );

        var (expiredPlaintext, expiredPrefix, expiredHash) = hasher.Generate();
        var expiredToken = PersonalAccessToken.Create(
            user.Id,
            "Expired",
            expiredPrefix,
            expiredHash,
            PersonalAccessTokenScope.Read,
            now.AddDays(-2),
            now.AddDays(-1)
        );

        await using (var setup = database.CreateContext())
        {
            setup.Users.Add(user);
            setup.PersonalAccessTokens.AddRange(activeToken, expiredToken);
            await setup.SaveChangesAsync();
        }

        await using (var context = database.CreateContext())
        {
            var authenticator = new PersonalAccessTokenAuthenticator(context, hasher, TimeProvider.System);

            var authenticated = await authenticator.AuthenticateAsync(activePlaintext, CancellationToken.None);
            Assert.NotNull(authenticated);
            Assert.Equal(activeToken.Id, authenticated.TokenId);
            Assert.Equal(user.Id, authenticated.UserId);
            Assert.Equal(PersonalAccessTokenScope.Write, authenticated.Scope);

            Assert.Null(await authenticator.AuthenticateAsync(expiredPlaintext, CancellationToken.None));
        }

        await using (var verify = database.CreateContext())
        {
            var persisted = await verify.PersonalAccessTokens.AsNoTracking().SingleAsync(t => t.Id == activeToken.Id);
            Assert.NotNull(persisted.LastUsedAtUtc);

            var repo = new PersonalAccessTokenRepository(verify);
            var activeList = await repo.ListActiveByUserAsync(user.Id, now, CancellationToken.None);
            Assert.Single(activeList);
            Assert.Equal(activeToken.Id, activeList[0].Id);
            Assert.Equal(1, await repo.CountActiveByUserAsync(user.Id, now, CancellationToken.None));

            Assert.False(await repo.DeleteByIdForUserAsync(activeToken.Id, Guid.CreateVersion7(), CancellationToken.None));
            Assert.True(await repo.DeleteByIdForUserAsync(activeToken.Id, user.Id, CancellationToken.None));
            Assert.False(await repo.DeleteByIdForUserAsync(activeToken.Id, user.Id, CancellationToken.None));
        }

        await using (var afterDelete = database.CreateContext())
        {
            var authenticator = new PersonalAccessTokenAuthenticator(afterDelete, hasher, TimeProvider.System);
            Assert.Null(await authenticator.AuthenticateAsync(activePlaintext, CancellationToken.None));
            Assert.False(await afterDelete.PersonalAccessTokens.AnyAsync(t => t.Id == activeToken.Id));
        }
    }
}
