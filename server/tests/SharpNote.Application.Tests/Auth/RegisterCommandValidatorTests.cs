using SharpNote.Application.Auth.Register;

namespace SharpNote.Application.Tests.Auth;

public class RegisterCommandValidatorTests
{
    private readonly RegisterCommandValidator _validator = new();

    [Fact]
    public void Valid_command_passes() => Assert.True(_validator.Validate(Valid()).IsValid);

    [Theory]
    [InlineData("not-an-email", "tom", "Passw0rd!", "Tom")]
    [InlineData("tom@example.com", "to", "Passw0rd!", "Tom")]
    [InlineData("tom@example.com", "ab\n", "Passw0rd!", "Tom")]
    [InlineData("tom@example.com", "tom!", "Passw0rd!", "Tom")]
    [InlineData("tom@example.com", "tom", "short", "Tom")]
    [InlineData("tom@example.com", "tom", "Passw0rd!", "")]
    public void Invalid_input_is_rejected(string email, string userName, string password, string displayName) =>
        Assert.False(_validator.Validate(new RegisterCommand(email, userName, password, displayName)).IsValid);

    [Theory]
    [InlineData("tom\0@example.com", "Tom", "Email")]
    [InlineData("tom@example.com", "T\0om", "DisplayName")]
    public void Nul_in_stored_text_is_rejected(string email, string displayName, string property)
    {
        var result = _validator.Validate(Valid() with { Email = email, DisplayName = displayName });

        Assert.Equal(property, Assert.Single(result.Errors).PropertyName);
    }

    private static RegisterCommand Valid() => new("tom@example.com", "tom", "Passw0rd!", "Tom");
}
