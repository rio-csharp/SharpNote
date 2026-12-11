using SharpNote.Application.Auth;

namespace SharpNote.Application.OAuth;

public static class OAuthScopeCatalog
{
    private static readonly string[] OrderedScopes = [AuthClaims.McpReadScope, AuthClaims.McpWriteScope, AuthClaims.McpManageScope];

    public static IReadOnlyList<string> SupportedScopes { get; } = Array.AsReadOnly(OrderedScopes);

    public static bool TryNormalizeRequest(string? rawScope, out IReadOnlyList<string> scopes)
    {
        var highest = -1;
        foreach (var part in Split(rawScope ?? string.Empty))
        {
            var index = Array.IndexOf(OrderedScopes, part);
            if (index < 0)
            {
                scopes = [];
                return false;
            }

            highest = Math.Max(highest, index);
        }

        scopes = highest < 0 ? SupportedScopes : OrderedScopes[..(highest + 1)];
        return true;
    }

    public static bool TryNormalizeSelection(string? selectedScope, out IReadOnlyList<string> scopes)
    {
        var highest = Array.IndexOf(OrderedScopes, selectedScope);
        scopes = OrderedScopes[..(highest + 1)];
        return highest >= 0;
    }

    public static IReadOnlyList<string> Split(string normalizedScope) =>
        normalizedScope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
