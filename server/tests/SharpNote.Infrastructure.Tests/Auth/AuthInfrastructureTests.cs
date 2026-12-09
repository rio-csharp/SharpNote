using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using SharpNote.Domain.Identity;
using SharpNote.Infrastructure.Auth;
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

        var legacyHasher = new PasswordHasher<object>(Options.Create(new PasswordHasherOptions { IterationCount = 10_000 }));
        var legacyHash = legacyHasher.HashPassword(null!, "Passw0rd!");

        Assert.True(hasher.Verify("Passw0rd!", legacyHash, out var needsRehash));
        Assert.True(needsRehash);
    }

    [Fact]
    public async Task JwtAccessTokenGenerator_issues_tokens_accepted_by_JwtValidationParametersProvider()
    {
        var options = Options.Create(JwtSettings);
        var signingKeys = new SymmetricJwtSigningKeyProvider(options);
        var generator = new JwtAccessTokenGenerator(options, signingKeys, TimeProvider.System);
        var validationProvider = new JwtValidationParametersProvider(options, signingKeys);
        var user = User.Create("tom", "tom@example.com", "Tom", "hash", DateTimeOffset.UtcNow);
        var issued = generator.Generate(user);

        var handler = new JsonWebTokenHandler { MapInboundClaims = false };
        var result = await handler.ValidateTokenAsync(issued.Value, validationProvider.CreateParameters());

        Assert.True(result.IsValid);
        Assert.Equal(user.Id.ToString(), result.ClaimsIdentity.FindFirst("sub")?.Value);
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
    public async Task Logout_revokes_all_active_tokens_in_the_session_family_and_cleanup_deletes_expired_rows()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var user = User.Create($"u_{suffix}", $"u_{suffix}@example.com", "User", "hash", now);

        await using (var setup = database.CreateContext())
        {
            setup.Users.Add(user);
            var service = new RefreshTokenService(
                new RefreshTokenStore(setup),
                new RefreshTokenHasher(),
                Options.Create(new AuthOptions { RefreshTokenLifetimeDays = 30 }),
                new FixedTimeProvider(now)
            );
            var initial = await service.StartSessionAsync(user.Id, CancellationToken.None);
            await setup.SaveChangesAsync();

            var consumption = await service.ConsumeAsync(initial.Value, CancellationToken.None);
            var rotated = await service.RotateSessionAsync(user.Id, consumption.FamilyId!.Value, CancellationToken.None);
            await setup.SaveChangesAsync();

            // Revoking using the rotated token still revokes the sibling active token in the same family.
            await service.RevokeAsync(initial.Value, CancellationToken.None);

            var secondConsumption = await service.ConsumeAsync(rotated.Value, CancellationToken.None);
            Assert.Null(secondConsumption.UserId);
        }

        await using (var cleanupContext = database.CreateContext())
        {
            var cleaner = new RefreshTokenStore(cleanupContext);
            var deleted = await cleaner.DeleteExpiredAsync(now.AddDays(31), 100, CancellationToken.None);
            Assert.True(deleted >= 2);
            Assert.False(await cleanupContext.RefreshTokens.AnyAsync(token => token.UserId == user.Id));
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
