using System.Net;
using System.Net.Sockets;
using System.Text;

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
        var addresses = await PublicIpAddressFilter.ResolveVerifiedPublicAddressesAsync(host, cancellationToken);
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
}
