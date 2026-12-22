using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using SharpNote.Domain.Media;
using SharpNote.Infrastructure.Media;
using SharpNote.Infrastructure.Notebooks;
using SharpNote.Infrastructure.Vault;

namespace SharpNote.Infrastructure.Tests.Media;

public sealed class S3AndMediaSignerTests
{
    private static IOptions<AccessCodeEncryptionOptions> CreateEncryptionOptions() =>
        Options.Create(new AccessCodeEncryptionOptions { KeyId = "default", Key = "qxyCpllCGjdGSsXYl79eq3cDUMTIraYgJe0IkF9xGwk=" });

    private static IOptions<MediaUploadTicketOptions> CreateUploadTicketOptions() =>
        Options.Create(new MediaUploadTicketOptions { Key = "c2hhcnBub3RlLWRldi11cGxvYWQtdGlja2V0LWtleSE=" });

    [Fact]
    public void S3SecretProtector_round_trips_and_binds_to_user_id()
    {
        var protector = new S3SecretProtector(CreateEncryptionOptions());
        var userA = Guid.NewGuid();
        var userB = Guid.NewGuid();

        var encrypted = protector.Protect(userA, "super-secret-key-123");
        Assert.NotEqual("super-secret-key-123", encrypted);
        Assert.Equal("super-secret-key-123", protector.Unprotect(userA, encrypted));
        Assert.ThrowsAny<CryptographicException>(() => protector.Unprotect(userB, encrypted));
    }

    [Fact]
    public void S3SigV4Presigner_generates_signed_put_and_get_urls()
    {
        var presigner = new S3SigV4Presigner(TimeProvider.System);
        var config = UserStorageConfig.Create(
            Guid.NewGuid(),
            true,
            "https://account.r2.cloudflarestorage.com",
            "auto",
            "my-bucket",
            "AKIAEXAMPLE",
            "enc",
            null,
            true,
            DateTimeOffset.UtcNow
        );

        var putUrl = presigner.PresignPut(config, "secret-key", "sharpnote/u/test.mp3", "audio/mpeg", 600);
        var getUrl = presigner.PresignGet(config, "secret-key", "sharpnote/u/test.mp3", 900);

        Assert.StartsWith("https://account.r2.cloudflarestorage.com/my-bucket/sharpnote/u/test.mp3?", putUrl);
        Assert.Contains("X-Amz-Algorithm=AWS4-HMAC-SHA256", putUrl);
        Assert.Contains("X-Amz-Signature=", putUrl);
        Assert.Contains("X-Amz-SignedHeaders=content-type%3Bhost", putUrl);
        Assert.Contains("X-Amz-SignedHeaders=host", getUrl);
    }

    [Fact]
    public void HmacMediaUrlSigner_verifies_valid_and_rejects_tampered_or_expired()
    {
        var signer = new HmacMediaUrlSigner(CreateEncryptionOptions(), TimeProvider.System);
        var mediaId = Guid.NewGuid();

        var relativeUrl = signer.SignRelativeUrl(mediaId, TimeSpan.FromMinutes(10));
        var query = new Uri("https://example.com" + relativeUrl).Query.TrimStart('?').Split('&');
        var exp = long.Parse(query[0].Split('=')[1]);
        var sig = query[1].Split('=')[1];

        Assert.True(signer.Verify(mediaId, exp, sig));
        Assert.False(signer.Verify(Guid.NewGuid(), exp, sig));
        Assert.False(signer.Verify(mediaId, exp + 1, sig));
        Assert.False(signer.Verify(mediaId, DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds(), sig));
    }

    [Fact]
    public void HmacMediaUploadTicketService_validates_rejects_tampered_expired_and_consumed_tickets()
    {
        var service = new HmacMediaUploadTicketService(CreateUploadTicketOptions(), TimeProvider.System);
        var userId = Guid.CreateVersion7();
        var notebookId = Guid.CreateVersion7();

        var issued = service.CreateTicket(userId, MediaKind.Audio, notebookId, TimeSpan.FromMinutes(10));
        Assert.True(service.TryValidate(issued.Ticket, out var payload));
        Assert.NotNull(payload);
        Assert.Equal(userId, payload.UserId);
        Assert.Equal(MediaKind.Audio, payload.Kind);
        Assert.Equal(notebookId, payload.NotebookId);

        Assert.False(service.TryValidate(issued.Ticket + "a", out _));
        Assert.False(service.TryValidate("invalid-ticket", out _));

        service.MarkConsumed(payload.TicketId, payload.ExpiresAtUtc);
        Assert.False(service.TryValidate(issued.Ticket, out _));

        var expired = service.CreateTicket(userId, null, null, TimeSpan.FromSeconds(-5));
        Assert.False(service.TryValidate(expired.Ticket, out _));
    }

    [Fact]
    public void MediaUploadTicketOptionsValidator_rejects_invalid_keys_and_accepts_32_byte_base64()
    {
        var validator = new MediaUploadTicketOptionsValidator();

        Assert.True(validator.Validate(null, new MediaUploadTicketOptions { Key = string.Empty }).Failed);
        Assert.True(validator.Validate(null, new MediaUploadTicketOptions { Key = "not-base64!" }).Failed);
        Assert.True(validator.Validate(null, new MediaUploadTicketOptions { Key = Convert.ToBase64String(new byte[16]) }).Failed);
        Assert.True(validator.Validate(null, CreateUploadTicketOptions().Value).Succeeded);
    }

    [Fact]
    public void UserVaultCrypto_encrypts_with_passphrase_and_rejects_wrong_passphrase()
    {
        var crypto = new UserVaultCrypto();
        var userId = Guid.NewGuid();
        var salt = crypto.GenerateSaltBase64();
        var rightKey = crypto.DeriveKey("my-strong-vault-passphrase", salt, 10_000);
        var wrongKey = crypto.DeriveKey("wrong-passphrase", salt, 10_000);

        var verifier = crypto.CreateVerifier(rightKey, userId);
        Assert.True(crypto.VerifyKey(rightKey, userId, verifier));
        Assert.False(crypto.VerifyKey(wrongKey, userId, verifier));

        var encrypted = crypto.Encrypt(rightKey, userId, "s3", "my-secret-access-key");
        Assert.StartsWith("v2:", encrypted);
        Assert.Equal("my-secret-access-key", crypto.Decrypt(rightKey, userId, "s3", encrypted));
        Assert.ThrowsAny<CryptographicException>(() => crypto.Decrypt(wrongKey, userId, "s3", encrypted));
    }
}
