using SharpNote.Application.Auth.Login;

namespace SharpNote.Application.Tests.Auth;

public class LoginCommandValidatorTests
{
    private readonly LoginCommandValidator _validator = new();

    [Theory]
    [InlineData("", "Passw0rd!")]
    [InlineData("tom", "")]
    [InlineData("", "")]
    public void Empty_identifier_or_password_is_invalid(string identifier, string password) =>
        Assert.False(_validator.Validate(new LoginCommand(identifier, password)).IsValid);

    [Fact]
    public void Overlong_identifier_or_password_is_invalid()
    {
        var identifier = new string('a', 257);
        var password = new string('a', 129);

        Assert.False(_validator.Validate(new LoginCommand(identifier, "Passw0rd!")).IsValid);
        Assert.False(_validator.Validate(new LoginCommand("tom", password)).IsValid);
    }

    [Fact]
    public void Identifier_with_nul_is_invalid()
    {
        var result = _validator.Validate(new LoginCommand("tom\0", "Passw0rd!"));

        Assert.Equal(nameof(LoginCommand.Identifier), Assert.Single(result.Errors).PropertyName);
    }

    [Fact]
    public void Password_with_nul_does_not_affect_validation() =>
        Assert.True(_validator.Validate(new LoginCommand("tom", "Pass\0w0rd!")).IsValid);

    [Theory]
    [InlineData("tom@example.com")]
    [InlineData("tom")]
    public void Non_empty_credentials_are_valid(string identifier) =>
        Assert.True(_validator.Validate(new LoginCommand(identifier, "Passw0rd!")).IsValid);
}
