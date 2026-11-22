namespace SharpNote.Infrastructure.Auth;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public bool RegistrationEnabled { get; set; }

    public int RefreshTokenLifetimeDays { get; set; } = 30;
}
