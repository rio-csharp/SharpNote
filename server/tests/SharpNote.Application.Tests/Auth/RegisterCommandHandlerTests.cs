using SharpNote.Application.Auth;
using SharpNote.Application.Auth.Register;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Auth;

public class RegisterCommandHandlerTests
{
    private readonly FakeUserRepository _users = new();
    private readonly FakeNotebookShareRepository _shares = new();
    private readonly FakeUnitOfWork _unitOfWork = new();
    private readonly FakePasswordHasher _passwordHasher = new();
    private readonly FakeAccessTokenGenerator _accessTokens = new();
    private readonly FakeRefreshTokenService _refreshTokens = new();
    private readonly FakeRegistrationPolicy _registration = new();

    public RegisterCommandHandlerTests() => _unitOfWork.OnSave = () =>
    {
        _users.Commit();
        _shares.Commit();
    };

    [Fact]
    public async Task Valid_command_creates_the_user_and_returns_a_session()
    {
        var result = await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        Assert.Equal("tom", result.Value!.User.UserName);
        Assert.Equal("tom@example.com", result.Value.User.Email);
        Assert.Equal("token-for-tom", result.Value.AccessToken);
        Assert.Equal("refresh-1", result.Value.RefreshToken);
        Assert.Single(_users.Users);
        Assert.Equal(1, _unitOfWork.SaveChangesCount);
        Assert.Single(_refreshTokens.IssuedFor);
    }

    [Fact]
    public async Task Password_is_hashed_before_it_reaches_the_entity()
    {
        await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.Equal("hashed:Passw0rd!", _users.Users[0].PasswordHash);
    }

    [Fact]
    public async Task Email_is_trimmed_and_lowercased_before_it_is_stored()
    {
        await Handle("  Tom@Example.COM  ", "tom", "Passw0rd!", "Tom");

        Assert.Equal("tom@example.com", _users.Users[0].Email);
    }

    [Fact]
    public async Task User_name_is_trimmed_and_lowercased_before_it_is_stored()
    {
        await Handle("tom@example.com", "  Tom  ", "Passw0rd!", "Tom");

        Assert.Equal("tom", _users.Users[0].UserName);
    }

    [Fact]
    public async Task Duplicate_email_is_rejected_with_a_conflict()
    {
        await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        var result = await Handle("TOM@example.com", "tommy", "Passw0rd!", "Tommy");

        Assert.Equal(AuthErrors.EmailAlreadyRegistered, result.Error);
        Assert.Single(_users.Users);
        Assert.Equal(1, _unitOfWork.SaveChangesCount);

        // Only the first, successful registration minted a refresh token.
        Assert.Single(_refreshTokens.IssuedFor);
    }

    [Fact]
    public async Task Duplicate_user_name_is_rejected_with_a_conflict()
    {
        await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        var result = await Handle("other@example.com", "TOM", "Passw0rd!", "Other");

        Assert.Equal(AuthErrors.UserNameTaken, result.Error);
        Assert.Single(_users.Users);
        Assert.Equal(1, _unitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task An_email_taken_by_a_concurrent_request_is_reported_as_a_conflict()
    {
        RaceWith(User.Create("tommy", "tom@example.com", "Tommy", "hashed:Passw0rd!", DateTimeOffset.UnixEpoch));

        var result = await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.Equal(AuthErrors.EmailAlreadyRegistered, result.Error);
    }

    [Fact]
    public async Task A_user_name_taken_by_a_concurrent_request_is_reported_as_a_conflict()
    {
        RaceWith(User.Create("tom", "other@example.com", "Other", "hashed:Passw0rd!", DateTimeOffset.UnixEpoch));

        var result = await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.Equal(AuthErrors.UserNameTaken, result.Error);
    }

    [Fact]
    public async Task Registration_claims_pending_shares_and_keeps_the_highest_role_on_duplicates()
    {
        var notebookId = Guid.CreateVersion7();
        var otherNotebookId = Guid.CreateVersion7();
        var earlier = DateTimeOffset.UnixEpoch;
        var later = earlier.AddMinutes(5);

        _shares.Seed(NotebookShare.Create(notebookId, "tom", null, NotebookRole.Read, earlier));
        _shares.Seed(NotebookShare.Create(notebookId, "tom@example.com", null, NotebookRole.Write, later));
        _shares.Seed(NotebookShare.Create(otherNotebookId, "tom@example.com", null, NotebookRole.Manage, later));

        var result = await Handle("tom@example.com", "tom", "Passw0rd!", "Tom");

        Assert.True(result.IsSuccess);
        var userId = result.Value!.User.Id;
        Assert.Equal(2, _shares.Shares.Count);

        var merged = Assert.Single(_shares.Shares, share => share.NotebookId == notebookId);
        Assert.Equal(userId, merged.RecipientId);
        Assert.Equal(NotebookRole.Write, merged.Role);
        Assert.Equal(earlier, merged.GrantedAtUtc);

        var other = Assert.Single(_shares.Shares, share => share.NotebookId == otherNotebookId);
        Assert.Equal(userId, other.RecipientId);
        Assert.Equal(NotebookRole.Manage, other.Role);
    }

    [Fact]
    public async Task Registration_is_refused_when_the_deployment_disables_it()
    {
        _registration.AllowsNewUsers = false;

        var result = await new RegisterCommandHandler(_users, _shares, _unitOfWork, TimeProvider.System, _registration, _passwordHasher, _accessTokens, _refreshTokens)
            .Handle(new RegisterCommand("tom@example.com", "tom", "Passw0rd!", "Tom"), CancellationToken.None);

        Assert.Equal(AuthErrors.RegistrationDisabled, result.Error);
        Assert.Empty(_users.Users);
        Assert.Equal(0, _unitOfWork.SaveChangesCount);
    }

    private void RaceWith(User winner)
    {
        _unitOfWork.OnSave = () => _users.Seed(winner);
        _unitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException());
    }

    private Task<Result<AuthSessionResponse>> Handle(string email, string userName, string password, string displayName)
        => new RegisterCommandHandler(_users, _shares, _unitOfWork, TimeProvider.System, _registration, _passwordHasher, _accessTokens, _refreshTokens)
            .Handle(new RegisterCommand(email, userName, password, displayName), CancellationToken.None);
}
