using SharpNote.Application.Auth.Logout;
using SharpNote.Application.Auth.RefreshSession;

namespace SharpNote.Application.Tests.Auth;

public class TokenCommandValidatorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Empty_tokens_are_invalid(string token)
    {
        Assert.False(new RefreshTokenCommandValidator().Validate(new RefreshTokenCommand(token)).IsValid);
        Assert.False(new LogoutCommandValidator().Validate(new LogoutCommand(token)).IsValid);
    }

    [Fact]
    public void Overlong_tokens_are_invalid()
    {
        var token = new string('a', 129);

        Assert.False(new RefreshTokenCommandValidator().Validate(new RefreshTokenCommand(token)).IsValid);
        Assert.False(new LogoutCommandValidator().Validate(new LogoutCommand(token)).IsValid);
    }

    [Fact]
    public void A_normal_token_is_valid()
    {
        Assert.True(new RefreshTokenCommandValidator().Validate(new RefreshTokenCommand("refresh-1")).IsValid);
        Assert.True(new LogoutCommandValidator().Validate(new LogoutCommand("refresh-1")).IsValid);
    }
}
