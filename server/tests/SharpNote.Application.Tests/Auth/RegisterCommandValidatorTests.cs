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
    public void Invalid_input_is_rejected(string email, string userName, string password, string displayName)
        => Assert.False(
            _validator.Validate(new RegisterCommand(email, userName, password, displayName)).IsValid);

    private static RegisterCommand Valid() => new("tom@example.com", "tom", "Passw0rd!", "Tom");
}
