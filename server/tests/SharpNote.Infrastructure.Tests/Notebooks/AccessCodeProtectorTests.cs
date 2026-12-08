using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;
using System.Security.Cryptography;

namespace SharpNote.Infrastructure.Tests.Notebooks;

public class AccessCodeProtectorTests
{
    private static readonly AccessCode Code = AccessCode.Parse("ABCD-EFGH-JKMN-PQRS");

    private readonly AccessCodeProtector _protector = TestAccessCodeProtector.Create();

    [Fact]
    public void A_protected_code_reads_back_unchanged()
        => Assert.Equal(Code, _protector.Unprotect(_protector.Protect(Code)));

    [Fact]
    public void A_protected_code_does_not_contain_the_code_in_any_encoding()
    {
        var protectedValue = _protector.Protect(Code);
        var decoded = Convert.FromBase64String(protectedValue);

        Assert.DoesNotContain("ABCD", protectedValue);
        Assert.True(decoded.AsSpan().IndexOf("ABCD"u8) < 0);
    }

    [Fact]
    public void Protecting_the_same_code_twice_gives_different_values()
        => Assert.NotEqual(_protector.Protect(Code), _protector.Protect(Code));

    [Fact]
    public void A_protected_code_fits_the_column()
        => Assert.Equal(AccessCodeProtector.ProtectedLength, _protector.Protect(Code).Length);

    [Fact]
    public void A_protected_code_cannot_be_read_with_another_key()
    {
        var protectedValue = _protector.Protect(Code);

        Assert.ThrowsAny<CryptographicException>(() => TestAccessCodeProtector.Create(TestAccessCodeProtector.OtherKey).Unprotect(protectedValue));
    }

    [Fact]
    public void A_tampered_value_is_rejected()
    {
        var payload = Convert.FromBase64String(_protector.Protect(Code));
        payload[^1] ^= 0x01;

        Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect(Convert.ToBase64String(payload)));
    }

    [Fact]
    public void A_truncated_value_is_rejected()
        => Assert.ThrowsAny<CryptographicException>(() => _protector.Unprotect(Convert.ToBase64String(new byte[10])));

    [Theory]
    [InlineData("")]
    [InlineData("not base64")]
    [InlineData("AAECAwQFBgcICQoLDA0ODw==")]
    public void A_key_must_be_a_base64_encoded_32_byte_value(string key)
        => Assert.Throws<InvalidOperationException>(() => TestAccessCodeProtector.Create(key));

    [Fact]
    public void The_options_accept_a_valid_key_and_reject_a_missing_one()
    {
        Assert.True(AccessCodeEncryptionOptions.TryReadKey(TestAccessCodeProtector.Key, out var bytes));
        Assert.Equal(AccessCodeEncryptionOptions.KeyLength, bytes.Length);
        Assert.False(AccessCodeEncryptionOptions.TryReadKey(null, out _));
    }
}
