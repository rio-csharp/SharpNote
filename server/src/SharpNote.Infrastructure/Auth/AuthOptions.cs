namespace SharpNote.Infrastructure.Auth;

public sealed class AuthOptions
{
    public const string SectionName = "Auth";

    public int RefreshTokenLifetimeDays { get; set; } = 30;

    public void Validate()
    {
        if (RefreshTokenLifetimeDays <= 0)
        {
            throw new InvalidOperationException($"'{SectionName}:RefreshTokenLifetimeDays' must be positive.");
        }
    }
}
