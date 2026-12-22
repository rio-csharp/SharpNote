using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;

namespace SharpNote.Infrastructure.Tests.Notebooks;

public class AccessCodeProtectorTests
{
    private static readonly Guid NotebookId = Guid.CreateVersion7();
    private static readonly Guid OtherNotebookId = Guid.CreateVersion7();
    private static readonly AccessCode Code = AccessCode.Parse("ABCD-EFGH-JKMN-PQRS");

    private readonly AccessCodeProtector _protector = TestAccessCodeProtector.Create();

    [Fact]
    public void A_protected_code_reads_back_unchanged() =>
        Assert.Equal(Code, _protector.Unprotect(NotebookId, _protector.Protect(NotebookId, Code)));

    [Fact]
    public void A_protected_code_is_bound_to_its_notebook_as_aad()
    {
        var protectedValue = _protector.Protect(NotebookId, Code);

        Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect(OtherNotebookId, protectedValue));
    }

    [Fact]
    public void A_protected_code_does_not_contain_the_code_in_any_encoding()
    {
        var protectedValue = _protector.Protect(NotebookId, Code);
        var payload = protectedValue.Split(':', 3)[2];
        var decoded = Convert.FromBase64String(payload);

        Assert.DoesNotContain("ABCD", protectedValue);
        Assert.True(decoded.AsSpan().IndexOf("ABCD"u8) < 0);
    }

    [Fact]
    public void Protecting_the_same_code_twice_gives_different_values() =>
        Assert.NotEqual(_protector.Protect(NotebookId, Code), _protector.Protect(NotebookId, Code));

    [Fact]
    public void A_protected_code_uses_versioned_key_id_format() =>
        Assert.StartsWith("v1:default:", _protector.Protect(NotebookId, Code), StringComparison.Ordinal);

    [Fact]
    public void A_protected_code_cannot_be_read_with_another_key()
    {
        var protectedValue = _protector.Protect(NotebookId, Code);

        Assert.ThrowsAny<CryptographicException>(() =>
            TestAccessCodeProtector.Create(TestAccessCodeProtector.OtherKey).Unprotect(NotebookId, protectedValue)
        );
    }

    [Fact]
    public void Previous_keys_remain_readable_after_key_rotation()
    {
        var oldProtector = new AccessCodeProtector(
            Options.Create(new AccessCodeEncryptionOptions { KeyId = "v1", Key = TestAccessCodeProtector.Key })
        );
        var protectedByOld = oldProtector.Protect(NotebookId, Code);

        var rotatedProtector = new AccessCodeProtector(
            Options.Create(
                new AccessCodeEncryptionOptions
                {
                    KeyId = "v2",
                    Key = TestAccessCodeProtector.OtherKey,
                    PreviousKeys = new Dictionary<string, string> { ["v1"] = TestAccessCodeProtector.Key },
                }
            )
        );

        Assert.Equal(Code, rotatedProtector.Unprotect(NotebookId, protectedByOld));
        Assert.StartsWith("v1:v2:", rotatedProtector.Protect(NotebookId, Code), StringComparison.Ordinal);
    }

    [Fact]
    public void A_tampered_value_is_rejected()
    {
        var parts = _protector.Protect(NotebookId, Code).Split(':', 3);
        var payload = Convert.FromBase64String(parts[2]);
        payload[^1] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() =>
            _protector.Unprotect(NotebookId, $"{parts[0]}:{parts[1]}:{Convert.ToBase64String(payload)}")
        );
    }

    [Fact]
    public void A_truncated_value_is_rejected() =>
        Assert.ThrowsAny<CryptographicException>(() =>
            _protector.Unprotect(NotebookId, $"v1:default:{Convert.ToBase64String(new byte[10])}")
        );

    [Theory]
    [InlineData("")]
    [InlineData("not base64")]
    [InlineData("AAECAwQFBgcICQoLDA0ODw==")]
    public void A_key_must_be_a_base64_encoded_32_byte_value(string key) =>
        Assert.Throws<InvalidOperationException>(() => TestAccessCodeProtector.Create(key));

    [Fact]
    public void The_options_accept_a_valid_key_and_reject_a_missing_one()
    {
        Assert.True(AccessCodeEncryptionOptions.TryReadKey(TestAccessCodeProtector.Key, out var bytes));
        Assert.Equal(AccessCodeEncryptionOptions.KeyLength, bytes.Length);
        Assert.False(AccessCodeEncryptionOptions.TryReadKey(null, out _));
    }

    [Fact]
    public void Active_and_historical_key_id_collision_is_rejected()
    {
        var validator = new AccessCodeEncryptionOptionsValidator();
        var options = new AccessCodeEncryptionOptions
        {
            KeyId = "v1",
            Key = TestAccessCodeProtector.Key,
            PreviousKeys = new Dictionary<string, string> { ["v1"] = TestAccessCodeProtector.OtherKey },
        };

        Assert.True(validator.Validate(null, options).Failed);
        Assert.Throws<InvalidOperationException>(() => new AccessCodeProtector(Options.Create(options)));
    }
}
