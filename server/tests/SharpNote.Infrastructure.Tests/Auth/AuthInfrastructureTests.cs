using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Application.Auth;
using SharpNote.Application.Sessions;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Auth;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Auth;

public class AuthInfrastructureTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    private static readonly JwtOptions JwtSettings = new()
    {
        Issuer = "SharpNote",
        Audience = "SharpNote",
        SigningKey = "integration-test-signing-key-long-enough-to-pass",
        AccessTokenLifetimeMinutes = 15,
    };

    [Fact]
    public void PasswordHasher_hashes_verifies_and_flags_older_iteration_counts_for_rehash()
    {
        var hasher = new PasswordHasher();
        var currentHash = hasher.Hash("Passw0rd!");

        Assert.True(hasher.Verify("Passw0rd!", currentHash, out var currentNeedsRehash));
        Assert.False(currentNeedsRehash);

        Assert.False(hasher.Verify("wrong", currentHash, out var wrongNeedsRehash));
        Assert.False(wrongNeedsRehash);

        Assert.False(hasher.Verify("Passw0rd!", "not-base64-@@@", out _));

        var legacyHasher = new PasswordHasher(10_000);
        var legacyHash = legacyHasher.Hash("Passw0rd!");

        Assert.True(hasher.Verify("Passw0rd!", legacyHash, out var needsRehash));
        Assert.True(needsRehash);
    }

    [Fact]
    public async Task JwtAccessTokenGenerator_issues_tokens_with_sid_accepted_by_JwtValidationParametersProvider()
    {
        var options = Options.Create(JwtSettings);
        var signingKeys = new SymmetricJwtSigningKeyProvider(options);
        var generator = new JwtAccessTokenGenerator(options, signingKeys, TimeProvider.System);
        var validationProvider = new JwtValidationParametersProvider(options, signingKeys);
        var user = User.Create("tom", "tom@example.com", "Tom", "hash", DateTimeOffset.UtcNow);
        var sessionId = Guid.CreateVersion7();
        var issued = generator.Generate(user, sessionId);

        var handler = new JsonWebTokenHandler { MapInboundClaims = false };
        var result = await handler.ValidateTokenAsync(issued.Value, validationProvider.CreateParameters());

        Assert.True(result.IsValid);
        Assert.Equal(user.Id.ToString(), result.ClaimsIdentity.FindFirst(AuthClaims.Subject)?.Value);
        Assert.Equal(sessionId.ToString(), result.ClaimsIdentity.FindFirst(AuthClaims.SessionId)?.Value);
    }

    [Fact]
    public async Task JwtValidation_rejects_tokens_signed_with_disallowed_algorithms()
    {
        var settings = new JwtOptions
        {
            Issuer = JwtSettings.Issuer,
            Audience = JwtSettings.Audience,
            SigningKey = new string('k', 64),
            AccessTokenLifetimeMinutes = 15,
        };
        var options = Options.Create(settings);
        var validationProvider = new JwtValidationParametersProvider(options, new SymmetricJwtSigningKeyProvider(options));
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey));
        var now = DateTime.UtcNow;
        var token = new JsonWebTokenHandler().CreateToken(
            new SecurityTokenDescriptor
            {
                Issuer = settings.Issuer,
                Audience = settings.Audience,
                Subject = new ClaimsIdentity([new Claim("sub", Guid.CreateVersion7().ToString())]),
                IssuedAt = now,
                Expires = now.AddMinutes(5),
                SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha512),
            }
        );

        var result = await new JsonWebTokenHandler { MapInboundClaims = false }.ValidateTokenAsync(
            token,
            validationProvider.CreateParameters()
        );

        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task Logout_revokes_session_and_cleanup_deletes_expired_refresh_tokens()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var user = User.Create($"u_{suffix}", $"u_{suffix}@example.com", "User", "hash", now);
        var policy = new SessionPolicy(SessionType.FirstParty, TimeSpan.FromDays(30), TimeSpan.FromSeconds(30));

        Guid sessionId;
        await using (var setup = database.CreateContext())
        {
            setup.Users.Add(user);
            var service = new SessionService(
                new SessionStore(setup),
                new RefreshTokenHasher(),
                new UnitOfWork(setup, new PostgreSqlDbExceptionTranslator()),
                new FixedTimeProvider(now)
            );
            var started = service.StartSession(user.Id, policy);
            sessionId = started.SessionId;
            await setup.SaveChangesAsync();

            await using var tx = await setup.Database.BeginTransactionAsync();
            var rotated = await service.RotateAsync(started.RefreshToken.Value, policy, CancellationToken.None);
            Assert.Equal(SessionRotationStatus.Rotated, rotated.Status);
            await setup.SaveChangesAsync();
            await tx.CommitAsync();

            await service.RevokeByRefreshTokenAsync(
                started.RefreshToken.Value,
                SessionType.FirstParty,
                SessionRevocationReason.Logout,
                RefreshTokenRevocationReason.Logout,
                CancellationToken.None
            );

            await using var tx2 = await setup.Database.BeginTransactionAsync();
            var afterLogout = await service.RotateAsync(rotated.RefreshToken!.Value, policy, CancellationToken.None);
            Assert.Equal(SessionRotationStatus.Invalid, afterLogout.Status);
        }

        await using (var cleanupContext = database.CreateContext())
        {
            var cleaner = new SessionStore(cleanupContext);
            var deleted = await cleaner.DeleteExpiredAsync(now.AddDays(31), 100, CancellationToken.None);
            Assert.True(deleted >= 2);
            Assert.False(await cleanupContext.RefreshTokens.AnyAsync(token => token.SessionId == sessionId));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
