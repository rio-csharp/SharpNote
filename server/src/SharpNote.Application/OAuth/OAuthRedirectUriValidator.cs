namespace SharpNote.Application.OAuth;

public static class OAuthRedirectUriValidator
{
    public static bool IsValid(string? uri)
    {
        if (string.IsNullOrWhiteSpace(uri) || uri.Length > 2048)
        {
            return false;
        }

        if (!Uri.TryCreate(uri.Trim(), UriKind.Absolute, out var parsed))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(parsed.Fragment) || !string.IsNullOrEmpty(parsed.UserInfo))
        {
            return false;
        }

        if (string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            return parsed.IsLoopback
                || string.Equals(parsed.Host, "localhost", StringComparison.OrdinalIgnoreCase)
                || string.Equals(parsed.Host, "127.0.0.1", StringComparison.Ordinal)
                || string.Equals(parsed.Host, "::1", StringComparison.Ordinal);
        }

        return false;
    }
}
