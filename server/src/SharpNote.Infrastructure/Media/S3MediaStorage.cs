using System.Net;
using System.Net.Http.Headers;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Infrastructure.Media;

internal sealed class S3MediaStorage : IMediaStorage, IDisposable
{
    private const int MaxTransientRetries = 2;

    private readonly HttpClient _httpClient;
    private readonly S3SigV4Signer _signer;

    public S3MediaStorage(MediaOptions options, TimeProvider timeProvider)
        : this(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) }, options, timeProvider) { }

    internal S3MediaStorage(HttpMessageHandler handler, MediaOptions options, TimeProvider timeProvider)
    {
        _httpClient = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        _signer = new S3SigV4Signer(options, timeProvider);
    }

    public void Dispose() => _httpClient.Dispose();

    public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
    {
        var startPosition = content.CanSeek ? content.Position : 0;
        using var response = await SendWithRetryAsync(
            attempt =>
            {
                if (attempt > 0 && content.CanSeek)
                {
                    content.Position = startPosition;
                }

                var request = _signer.CreateSignedRequest(HttpMethod.Put, storageKey);
                var streamContent = new StreamContent(new NonClosingStream(content));
                if (!string.IsNullOrWhiteSpace(contentType))
                {
                    streamContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
                }

                request.Content = streamContent;
                return request;
            },
            content.CanSeek,
            cancellationToken
        );

        response.EnsureSuccessStatusCode();
    }

    public async Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        var response = await SendWithRetryAsync(
            _ => _signer.CreateSignedRequest(HttpMethod.Get, storageKey),
            canRetry: true,
            cancellationToken
        );

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            response.Dispose();
            return null;
        }

        try
        {
            response.EnsureSuccessStatusCode();
            var inner = await response.Content.ReadAsStreamAsync(cancellationToken);
            return new HttpResponseStream(response, inner);
        }
        catch
        {
            response.Dispose();
            throw;
        }
    }

    public async Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken)
    {
        using var response = await SendWithRetryAsync(
            _ => _signer.CreateSignedRequest(HttpMethod.Head, storageKey),
            canRetry: true,
            cancellationToken
        );

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return false;
        }

        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        using var response = await SendWithRetryAsync(
            _ => _signer.CreateSignedRequest(HttpMethod.Delete, storageKey),
            canRetry: true,
            cancellationToken
        );

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return;
        }

        response.EnsureSuccessStatusCode();
    }

    private async Task<HttpResponseMessage> SendWithRetryAsync(
        Func<int, HttpRequestMessage> createRequest,
        bool canRetry,
        CancellationToken cancellationToken
    )
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = createRequest(attempt);
            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (Exception ex) when (canRetry && attempt < MaxTransientRetries && IsTransientException(ex, cancellationToken))
            {
                await DelayRetryAsync(attempt, cancellationToken);
                continue;
            }

            if (canRetry && attempt < MaxTransientRetries && IsTransientStatus(response.StatusCode))
            {
                response.Dispose();
                await DelayRetryAsync(attempt, cancellationToken);
                continue;
            }

            return response;
        }
    }

    private static bool IsTransientStatus(HttpStatusCode statusCode) =>
        statusCode
            is HttpStatusCode.InternalServerError
                or HttpStatusCode.BadGateway
                or HttpStatusCode.ServiceUnavailable
                or HttpStatusCode.GatewayTimeout;

    private static bool IsTransientException(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested);

    private static Task DelayRetryAsync(int attempt, CancellationToken cancellationToken) =>
        Task.Delay(TimeSpan.FromMilliseconds(150 * (attempt + 1)), cancellationToken);
}
