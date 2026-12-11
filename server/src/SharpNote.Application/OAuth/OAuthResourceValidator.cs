using SharpNote.Application.OAuth.Abstractions;

namespace SharpNote.Application.OAuth;

public static class OAuthResourceValidator
{
    public static bool TryNormalize(string? rawResource, IOAuthSettings settings, out string normalizedResource)
    {
        var canonicalMcpResource = settings.McpResourceUri.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(rawResource))
        {
            normalizedResource = canonicalMcpResource;
            return true;
        }

        var trimmed = rawResource.Trim().TrimEnd('/');
        if (
            string.Equals(trimmed, canonicalMcpResource, StringComparison.OrdinalIgnoreCase)
            || string.Equals(trimmed, settings.PublicBaseUrl.TrimEnd('/'), StringComparison.OrdinalIgnoreCase)
        )
        {
            normalizedResource = canonicalMcpResource;
            return true;
        }

        normalizedResource = string.Empty;
        return false;
    }
}
