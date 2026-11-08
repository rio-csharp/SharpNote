namespace SharpNote.Application.Auth;

public static class AuthInput
{
    public static string NormalizeIdentifier(string? value) => value?.Trim().ToLowerInvariant() ?? string.Empty;

    public static string NormalizeDisplayName(string? value) => value?.Trim() ?? string.Empty;
}
