using SharpNote.Domain.Identity;

namespace SharpNote.Application.PersonalAccessTokens;

public static class PersonalAccessTokenScopeNames
{
    public const string ReadOnly = "read";
    public const string ReadWrite = "read_write";

    public static string Format(PersonalAccessTokenScope scope) =>
        scope switch
        {
            PersonalAccessTokenScope.ReadOnly => ReadOnly,
            PersonalAccessTokenScope.ReadWrite => ReadWrite,
            _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, "Unknown personal access token scope."),
        };

    public static bool TryParse(string? value, out PersonalAccessTokenScope scope)
    {
        if (string.Equals(value?.Trim(), ReadOnly, StringComparison.OrdinalIgnoreCase))
        {
            scope = PersonalAccessTokenScope.ReadOnly;
            return true;
        }

        if (string.Equals(value?.Trim(), ReadWrite, StringComparison.OrdinalIgnoreCase))
        {
            scope = PersonalAccessTokenScope.ReadWrite;
            return true;
        }

        scope = default;
        return false;
    }
}
