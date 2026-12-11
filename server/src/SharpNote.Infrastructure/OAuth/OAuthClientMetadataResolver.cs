using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using SharpNote.Application.OAuth;
using SharpNote.Application.OAuth.Abstractions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.OAuth;

public interface ICimdDocumentFetcher
{
    Task<string?> FetchJsonAsync(Uri uri, CancellationToken cancellationToken);
}

internal sealed class HttpCimdDocumentFetcher : ICimdDocumentFetcher, IDisposable
{
    private const int MaxMetadataBytes = 16 * 1024;
    private static readonly TimeSpan TotalFetchTimeout = TimeSpan.FromSeconds(5);
    private readonly HttpClient _httpClient;

    public HttpCimdDocumentFetcher()
    {
        var handler = new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            ConnectTimeout = TotalFetchTimeout,
            ConnectCallback = ConnectVerifiedPublicHostAsync,
        };

        _httpClient = new HttpClient(handler) { Timeout = Timeout.InfiniteTimeSpan };
        _httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public async Task<string?> FetchJsonAsync(Uri uri, CancellationToken cancellationToken)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(TotalFetchTimeout);

        using var response = await _httpClient.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, timeoutCts.Token);
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentLength is > MaxMetadataBytes)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(timeoutCts.Token);
        var buffer = new byte[MaxMetadataBytes + 1];
        var totalRead = 0;
        while (totalRead < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(totalRead, buffer.Length - totalRead), timeoutCts.Token);
            if (read == 0)
            {
                break;
            }

            totalRead += read;
        }

        return totalRead is 0 or > MaxMetadataBytes ? null : Encoding.UTF8.GetString(buffer, 0, totalRead);
    }

    public void Dispose() => _httpClient.Dispose();

    private static async ValueTask<Stream> ConnectVerifiedPublicHostAsync(
        SocketsHttpConnectionContext context,
        CancellationToken cancellationToken
    )
    {
        var host = context.DnsEndPoint.Host;
        var addresses = await ResolveVerifiedPublicAddressesAsync(host, cancellationToken);
        if (addresses.Length == 0)
        {
            throw new HttpRequestException("CIMD host did not resolve to a public IP address.");
        }

        Exception? lastException = null;
        foreach (var address in addresses)
        {
            var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
            try
            {
                await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken);
                return new NetworkStream(socket, ownsSocket: true);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                socket.Dispose();
                lastException = ex;
            }
            catch
            {
                socket.Dispose();
                throw;
            }
        }

        throw new HttpRequestException($"Unable to connect to verified CIMD host '{host}'.", lastException);
    }

    internal static async Task<IPAddress[]> ResolveVerifiedPublicAddressesAsync(string host, CancellationToken cancellationToken)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return [];
        }

        if (IPAddress.TryParse(host, out var directIp))
        {
            return OAuthClientMetadataResolver.IsPublicIp(directIp) ? [directIp] : [];
        }

        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
        }
        catch (SocketException)
        {
            return [];
        }

        return addresses.Length > 0 && addresses.All(OAuthClientMetadataResolver.IsPublicIp) ? addresses : [];
    }
}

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

    private async Task<ResolvedOAuthClient?> ResolveCimdAsync(Uri uri, CancellationToken cancellationToken)
    {
        if ((await HttpCimdDocumentFetcher.ResolveVerifiedPublicAddressesAsync(uri.Host, cancellationToken)).Length == 0)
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

    internal static bool IsPublicIp(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return !(
                b[0] == 0
                || b[0] == 10
                || b[0] == 127
                || (b[0] == 169 && b[1] == 254)
                || (b[0] == 172 && b[1] is >= 16 and <= 31)
                || (b[0] == 192 && b[1] == 168)
                || (b[0] == 100 && b[1] is >= 64 and <= 127)
            );
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.IsIPv6LinkLocal || address.IsIPv6SiteLocal || address.IsIPv6Multicast || address.Equals(IPAddress.IPv6None))
            {
                return false;
            }

            var b = address.GetAddressBytes();
            return (b[0] & 0xFE) != 0xFC;
        }

        return false;
    }

    private sealed record CimdDocument(
        [property: JsonPropertyName("client_id")] string? ClientId,
        [property: JsonPropertyName("client_name")] string? ClientName,
        [property: JsonPropertyName("redirect_uris")] List<string>? RedirectUris,
        [property: JsonPropertyName("application_type")] string? ApplicationType,
        [property: JsonPropertyName("token_endpoint_auth_method")] string? TokenEndpointAuthMethod
    );
}
