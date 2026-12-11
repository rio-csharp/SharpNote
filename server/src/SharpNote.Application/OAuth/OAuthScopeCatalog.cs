using SharpNote.Application.Auth;

namespace SharpNote.Application.OAuth;

public static class OAuthScopeCatalog
{
    public static readonly IReadOnlyList<string> SupportedScopes = [AuthClaims.McpReadScope, AuthClaims.McpWriteScope];

    public const string DefaultScope = $"{AuthClaims.McpReadScope} {AuthClaims.McpWriteScope}";

    public static bool TryNormalize(string? rawScope, out string normalizedScope, out IReadOnlyList<string> scopes)
    {
        if (string.IsNullOrWhiteSpace(rawScope))
        {
            scopes = SupportedScopes;
            normalizedScope = DefaultScope;
            return true;
        }

        var parts = rawScope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var accepted = new HashSet<string>(StringComparer.Ordinal);

        foreach (var part in parts)
        {
            if (part is not (AuthClaims.McpReadScope or AuthClaims.McpWriteScope))
            {
                normalizedScope = string.Empty;
                scopes = [];
                return false;
            }

            accepted.Add(part);
        }

        if (accepted.Count == 0)
        {
            scopes = SupportedScopes;
            normalizedScope = DefaultScope;
            return true;
        }

        if (accepted.Contains(AuthClaims.McpWriteScope))
        {
            accepted.Add(AuthClaims.McpReadScope);
        }

        var ordered = SupportedScopes.Where(accepted.Contains).ToArray();
        scopes = ordered;
        normalizedScope = string.Join(' ', ordered);
        return true;
    }

    public static IReadOnlyList<string> Split(string normalizedScope) =>
        normalizedScope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
