namespace SharpNote.Application.OAuth;

public static class OAuthRedirectUriValidator
{
    private static readonly string[] NativeLoopbackOrigins = ["http://127.0.0.1", "http://localhost", "http://[::1]"];

    public static bool IsNativeLoopbackMatch(string registeredUri, string requestedUri)
    {
        foreach (var origin in NativeLoopbackOrigins)
        {
            if (
                !registeredUri.StartsWith(origin, StringComparison.Ordinal)
                || (registeredUri.Length > origin.Length && registeredUri[origin.Length] != '/')
                || !requestedUri.StartsWith(origin + ":", StringComparison.Ordinal)
            )
            {
                continue;
            }

            var remainder = requestedUri.AsSpan(origin.Length + 1);
            var endOfPort = remainder.IndexOfAny('/', '?');
            var port = endOfPort < 0 ? remainder : remainder[..endOfPort];
            var suffix = endOfPort < 0 ? ReadOnlySpan<char>.Empty : remainder[endOfPort..];
            return ushort.TryParse(port, System.Globalization.NumberStyles.None, null, out var portNumber)
                && portNumber != 0
                && suffix.SequenceEqual(registeredUri.AsSpan(origin.Length));
        }

        return false;
    }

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
