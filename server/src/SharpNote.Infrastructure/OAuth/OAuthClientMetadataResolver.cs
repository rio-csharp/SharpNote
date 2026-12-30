using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using SharpNote.Application.OAuth;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.OAuth;

internal sealed class OAuthClientMetadataResolver(IOAuthClientStore clientStore, ICimdDocumentFetcher cimdFetcher)
    : IOAuthClientMetadataResolver
{
    public async Task<ResolvedOAuthClient?> ResolveAsync(string clientId, CancellationToken cancellationToken)
    {
        if (IsCimdUrl(clientId, out var cimdUri))
        {
            return await ResolveCimdAsync(cimdUri!, cancellationToken);
        }

        var stored = await clientStore.FindByClientIdAsync(clientId, cancellationToken);
        if (stored is null)
        {
            return null;
        }

        var redirectUris = JsonSerializer.Deserialize<List<string>>(stored.RedirectUrisJson) ?? [];
        return new ResolvedOAuthClient(stored.ClientId, stored.ClientName, redirectUris);
    }

    internal static bool IsCimdUrl(string clientId, out Uri? uri)
    {
        uri = null;
        if (!Uri.TryCreate(clientId, UriKind.Absolute, out var parsed))
        {
            return false;
        }

        if (
            !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrEmpty(parsed.UserInfo)
            || !string.IsNullOrEmpty(parsed.Fragment)
            || string.IsNullOrEmpty(parsed.AbsolutePath)
            || parsed.AbsolutePath == "/"
        )
        {
            return false;
        }

        uri = parsed;
        return true;
    }

    internal static bool IsPublicIp(IPAddress address) => PublicIpAddressFilter.IsPublic(address);

    private async Task<ResolvedOAuthClient?> ResolveCimdAsync(Uri uri, CancellationToken cancellationToken)
    {
        if ((await PublicIpAddressFilter.ResolveVerifiedPublicAddressesAsync(uri.Host, cancellationToken)).Length == 0)
        {
            return null;
        }

        string? json;
        try
        {
            json = await cimdFetcher.FetchJsonAsync(uri, cancellationToken);
        }
        catch (Exception)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        CimdDocument? doc;
        try
        {
            doc = JsonSerializer.Deserialize<CimdDocument>(json);
        }
        catch (JsonException)
        {
            return null;
        }

        if (
            doc is null
            || !string.Equals(doc.ClientId, uri.OriginalString, StringComparison.Ordinal)
            || doc.RedirectUris is null
            || doc.RedirectUris.Count == 0
            || doc.RedirectUris.Count > OAuthClient.MaxRedirectUris
            || doc.RedirectUris.Any(u => !OAuthRedirectUriValidator.IsValid(u))
            || (doc.ApplicationType is not null and not "web" and not "native")
        )
        {
            return null;
        }

        var name = string.IsNullOrWhiteSpace(doc.ClientName) ? uri.Host : doc.ClientName.Trim();
        if (name.Length > OAuthClient.MaxClientNameLength)
        {
            name = name[..OAuthClient.MaxClientNameLength];
        }

        var allowsLoopbackPort = doc.ApplicationType == "native" || (doc.ApplicationType is null && doc.TokenEndpointAuthMethod == "none");

        return new ResolvedOAuthClient(uri.OriginalString, name, doc.RedirectUris.Select(u => u.Trim()).ToArray(), allowsLoopbackPort);
    }

    private sealed record CimdDocument(
        [property: JsonPropertyName("client_id")] string? ClientId,
        [property: JsonPropertyName("client_name")] string? ClientName,
        [property: JsonPropertyName("redirect_uris")] List<string>? RedirectUris,
        [property: JsonPropertyName("application_type")] string? ApplicationType,
        [property: JsonPropertyName("token_endpoint_auth_method")] string? TokenEndpointAuthMethod
    );
}
