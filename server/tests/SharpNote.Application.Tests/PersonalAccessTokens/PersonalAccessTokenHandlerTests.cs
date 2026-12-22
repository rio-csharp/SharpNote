using SharpNote.Application.Auth.Shared;
using SharpNote.Application.PersonalAccessTokens;
using SharpNote.Application.PersonalAccessTokens.Abstractions;
using SharpNote.Application.PersonalAccessTokens.CreatePersonalAccessToken;
using SharpNote.Application.PersonalAccessTokens.ListPersonalAccessTokens;
using SharpNote.Application.PersonalAccessTokens.RevokePersonalAccessToken;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;

namespace SharpNote.Application.Tests.PersonalAccessTokens;

public sealed class PersonalAccessTokenHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Create_ValidRequest_PersistsHashedTokenAndReturnsPlaintextOnce()
    {
        var (currentUser, _, repo, hasher, uow, clock, user) = CreateHarness();
        var handler = new CreatePersonalAccessTokenCommandHandler(currentUser, repo, hasher, uow, clock);

        var expiresAt = Now.AddDays(30);
        var result = await handler.Handle(
            new CreatePersonalAccessTokenCommand("Claude Code", PersonalAccessTokenScope.Write, expiresAt),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        Assert.Equal("sn_pat_testpref_secret1", result.Value!.PlaintextToken);
        Assert.Equal("Claude Code", result.Value.Token.Name);
        Assert.Equal("sn_pat_testpref", result.Value.Token.TokenPrefix);
        Assert.Equal(PersonalAccessTokenScope.Write, result.Value.Token.Scope);
        Assert.Equal(expiresAt, result.Value.Token.ExpiresAtUtc);
        Assert.Equal(1, uow.SaveChangesCount);
        Assert.True(uow.Transactions.Single().Committed);
        Assert.Single(repo.Items);
        Assert.Equal(user.Id, repo.Items[0].UserId);
    }

    [Fact]
    public async Task Create_ExpirationInPast_ReturnsInvalidExpiration()
    {
        var (currentUser, _, repo, hasher, uow, clock, _) = CreateHarness();
        var handler = new CreatePersonalAccessTokenCommandHandler(currentUser, repo, hasher, uow, clock);

        var result = await handler.Handle(
            new CreatePersonalAccessTokenCommand("Cursor", PersonalAccessTokenScope.Read, Now),
            CancellationToken.None
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(PersonalAccessTokenErrors.InvalidExpiration.Code, result.Error!.Code);
        Assert.Equal(0, uow.SaveChangesCount);
    }

    [Fact]
    public async Task Create_WhenActiveLimitReached_ExcludesExpiredTokensAndEnforcesLimit()
    {
        var (currentUser, _, repo, hasher, uow, clock, user) = CreateHarness();
        repo.Add(
            PersonalAccessToken.Create(
                user.Id,
                "Expired",
                "sn_pat_exp00001",
                new string('E', 64),
                PersonalAccessTokenScope.Read,
                Now.AddDays(-2),
                Now.AddDays(-1)
            )
        );
        for (var i = 0; i < CreatePersonalAccessTokenCommandHandler.MaxActiveTokensPerUser - 1; i++)
        {
            repo.Add(
                PersonalAccessToken.Create(
                    user.Id,
                    $"Token {i}",
                    $"sn_pat_{i:D8}",
                    $"{i:D64}",
                    PersonalAccessTokenScope.Read,
                    Now.AddMinutes(-10),
                    null
                )
            );
        }

        var handler = new CreatePersonalAccessTokenCommandHandler(currentUser, repo, hasher, uow, clock);
        var allowed = await handler.Handle(
            new CreatePersonalAccessTokenCommand("Fiftieth", PersonalAccessTokenScope.Read, null),
            CancellationToken.None
        );
        Assert.True(allowed.IsSuccess);

        var blocked = await handler.Handle(
            new CreatePersonalAccessTokenCommand("Overflow", PersonalAccessTokenScope.Read, null),
            CancellationToken.None
        );

        Assert.False(blocked.IsSuccess);
        Assert.Equal(PersonalAccessTokenErrors.LimitReached.Code, blocked.Error!.Code);
    }

    [Fact]
    public async Task List_ReturnsOnlyCurrentUsersActiveTokens()
    {
        var (currentUser, _, repo, _, _, clock, user) = CreateHarness();
        var otherUserId = Guid.CreateVersion7();

        repo.Add(
            PersonalAccessToken.Create(user.Id, "Mine", "sn_pat_11111111", new string('1', 64), PersonalAccessTokenScope.Read, Now, null)
        );
        repo.Add(
            PersonalAccessToken.Create(
                user.Id,
                "Expired",
                "sn_pat_33333333",
                new string('3', 64),
                PersonalAccessTokenScope.Read,
                Now.AddDays(-2),
                Now.AddDays(-1)
            )
        );
        repo.Add(
            PersonalAccessToken.Create(
                otherUserId,
                "Theirs",
                "sn_pat_22222222",
                new string('2', 64),
                PersonalAccessTokenScope.Write,
                Now,
                null
            )
        );

        var handler = new ListPersonalAccessTokensQueryHandler(currentUser, repo, clock);
        var result = await handler.Handle(new ListPersonalAccessTokensQuery(), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!);
        Assert.Equal("Mine", item.Name);
        Assert.Equal(PersonalAccessTokenScope.Read, item.Scope);
    }

    [Fact]
    public async Task Revoke_OwnedToken_HardDeletesAndSecondAttemptReturnsNotFound()
    {
        var (currentUser, _, repo, _, _, _, user) = CreateHarness();
        var token = PersonalAccessToken.Create(
            user.Id,
            "Cursor",
            "sn_pat_11111111",
            new string('1', 64),
            PersonalAccessTokenScope.Write,
            Now.AddHours(-1),
            null
        );
        repo.Add(token);

        var handler = new RevokePersonalAccessTokenCommandHandler(currentUser, repo);

        var first = await handler.Handle(new RevokePersonalAccessTokenCommand(token.Id), CancellationToken.None);
        var second = await handler.Handle(new RevokePersonalAccessTokenCommand(token.Id), CancellationToken.None);

        Assert.True(first.IsSuccess);
        Assert.False(second.IsSuccess);
        Assert.Equal(PersonalAccessTokenErrors.NotFound.Code, second.Error!.Code);
        Assert.Empty(repo.Items);
    }

    [Fact]
    public async Task Revoke_OtherUsersToken_ReturnsNotFound()
    {
        var (currentUser, _, repo, _, _, _, _) = CreateHarness();
        var token = PersonalAccessToken.Create(
            Guid.CreateVersion7(),
            "Other",
            "sn_pat_11111111",
            new string('1', 64),
            PersonalAccessTokenScope.Read,
            Now.AddHours(-1),
            null
        );
        repo.Add(token);

        var handler = new RevokePersonalAccessTokenCommandHandler(currentUser, repo);
        var result = await handler.Handle(new RevokePersonalAccessTokenCommand(token.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(PersonalAccessTokenErrors.NotFound.Code, result.Error!.Code);
        Assert.Single(repo.Items);
    }

    [Fact]
    public void Validator_RejectsInvalidNameAndScope()
    {
        var validator = new CreatePersonalAccessTokenCommandValidator();

        Assert.False(validator.Validate(new CreatePersonalAccessTokenCommand("   ", PersonalAccessTokenScope.Read, null)).IsValid);
        Assert.False(validator.Validate(new CreatePersonalAccessTokenCommand("bad\0name", PersonalAccessTokenScope.Read, null)).IsValid);
        Assert.False(validator.Validate(new CreatePersonalAccessTokenCommand("Valid", (PersonalAccessTokenScope)999, null)).IsValid);
        Assert.True(validator.Validate(new CreatePersonalAccessTokenCommand("Valid", PersonalAccessTokenScope.Read, null)).IsValid);
        Assert.True(validator.Validate(new CreatePersonalAccessTokenCommand("Valid", PersonalAccessTokenScope.Write, null)).IsValid);
        Assert.True(validator.Validate(new CreatePersonalAccessTokenCommand("Valid", PersonalAccessTokenScope.Manage, null)).IsValid);
    }

    private static (
        CurrentUserService CurrentUser,
        FakeUserRepository Users,
        FakePersonalAccessTokenRepository Repo,
        FakePersonalAccessTokenHasher Hasher,
        FakeUnitOfWork Uow,
        MutableTimeProvider Clock,
        User User
    ) CreateHarness()
    {
        var clock = new MutableTimeProvider(Now);
        var users = new FakeUserRepository();
        var user = User.Create("alice", "alice@example.com", "Alice", "hash", Now);
        users.Seed(user);
        var accessor = new FakeCurrentUserAccessor { UserId = user.Id };
        var currentUser = new CurrentUserService(accessor, users);
        return (
            currentUser,
            users,
            new FakePersonalAccessTokenRepository(),
            new FakePersonalAccessTokenHasher(),
            new FakeUnitOfWork(),
            clock,
            user
        );
    }

    private sealed class FakePersonalAccessTokenRepository : IPersonalAccessTokenRepository
    {
        public List<PersonalAccessToken> Items { get; } = [];

        public void Add(PersonalAccessToken token) => Items.Add(token);

        public Task AcquireUserLockAsync(Guid userId, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<PersonalAccessToken>> ListActiveByUserAsync(
            Guid userId,
            DateTimeOffset nowUtc,
            CancellationToken cancellationToken
        ) =>
            Task.FromResult<IReadOnlyList<PersonalAccessToken>>(
                Items
                    .Where(token => token.UserId == userId && token.IsActive(nowUtc))
                    .OrderByDescending(token => token.CreatedAtUtc)
                    .ToList()
            );

        public Task<int> CountActiveByUserAsync(Guid userId, DateTimeOffset nowUtc, CancellationToken cancellationToken) =>
            Task.FromResult(Items.Count(token => token.UserId == userId && token.IsActive(nowUtc)));

        public Task<bool> DeleteByIdForUserAsync(Guid tokenId, Guid userId, CancellationToken cancellationToken)
        {
            var removed = Items.RemoveAll(token => token.Id == tokenId && token.UserId == userId);
            return Task.FromResult(removed == 1);
        }
    }

    private sealed class FakePersonalAccessTokenHasher : IPersonalAccessTokenHasher
    {
        private int _counter;

        public (string Plaintext, string Prefix, string Hash) Generate()
        {
            var index = ++_counter;
            return ($"sn_pat_testpref_secret{index}", "sn_pat_testpref", $"{index:D64}");
        }

        public bool HasExpectedPrefix(string token) => token.StartsWith("sn_pat_", StringComparison.Ordinal);

        public string? TryComputeHash(string token) => HasExpectedPrefix(token) ? new string('A', 64) : null;
    }
}
