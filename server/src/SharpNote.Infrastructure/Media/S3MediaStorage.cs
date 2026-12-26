using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using SharpNote.Application.Media;
using SharpNote.Application.Media.Abstractions;

namespace SharpNote.Infrastructure.Media;

internal sealed class S3MediaStorage : IMediaStorage, IDisposable
{
    private const string UnsignedPayload = "UNSIGNED-PAYLOAD";
    private const int MaxTransientRetries = 2;

    private readonly HttpClient _httpClient;
    private readonly MediaOptions _options;
    private readonly TimeProvider _timeProvider;

    public S3MediaStorage(MediaOptions options, TimeProvider timeProvider)
        : this(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) }, options, timeProvider) { }

    internal S3MediaStorage(HttpMessageHandler handler, MediaOptions options, TimeProvider timeProvider)
    {
        _httpClient = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
        _options = options;
        _timeProvider = timeProvider;
    }

    public void Dispose() => _httpClient.Dispose();

    public async Task SaveAsync(string storageKey, Stream content, string contentType, CancellationToken cancellationToken)
    {
        var startPosition = content.CanSeek ? content.Position : 0;
        for (var attempt = 0; ; attempt++)
        {
            if (attempt > 0 && content.CanSeek)
            {
                content.Position = startPosition;
            }

            using var request = CreateSignedRequest(HttpMethod.Put, storageKey);
            var streamContent = new StreamContent(new NonClosingStream(content));
            if (!string.IsNullOrWhiteSpace(contentType))
            {
                streamContent.Headers.ContentType = MediaTypeHeaderValue.Parse(contentType);
            }

            request.Content = streamContent;

            try
            {
                using var response = await SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (IsTransientStatus(response.StatusCode) && attempt < MaxTransientRetries && content.CanSeek)
                {
                    await DelayRetryAsync(attempt, cancellationToken);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                return;
            }
            catch (Exception ex) when (IsTransientException(ex, cancellationToken) && attempt < MaxTransientRetries && content.CanSeek)
            {
                await DelayRetryAsync(attempt, cancellationToken);
            }
        }
    }

    public async Task<Stream?> OpenReadAsync(string storageKey, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = CreateSignedRequest(HttpMethod.Get, storageKey);
            HttpResponseMessage response;
            try
            {
                response = await SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (Exception ex) when (IsTransientException(ex, cancellationToken) && attempt < MaxTransientRetries)
            {
                await DelayRetryAsync(attempt, cancellationToken);
                continue;
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                response.Dispose();
                return null;
            }

            if (IsTransientStatus(response.StatusCode) && attempt < MaxTransientRetries)
            {
                response.Dispose();
                await DelayRetryAsync(attempt, cancellationToken);
                continue;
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
    }

    public async Task<bool> ExistsAsync(string storageKey, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = CreateSignedRequest(HttpMethod.Head, storageKey);
            try
            {
                using var response = await SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return false;
                }

                if (IsTransientStatus(response.StatusCode) && attempt < MaxTransientRetries)
                {
                    await DelayRetryAsync(attempt, cancellationToken);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                return true;
            }
            catch (Exception ex) when (IsTransientException(ex, cancellationToken) && attempt < MaxTransientRetries)
            {
                await DelayRetryAsync(attempt, cancellationToken);
            }
        }
    }

    public async Task DeleteAsync(string storageKey, CancellationToken cancellationToken)
    {
        for (var attempt = 0; ; attempt++)
        {
            using var request = CreateSignedRequest(HttpMethod.Delete, storageKey);
            try
            {
                using var response = await SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
                if (response.StatusCode == HttpStatusCode.NotFound)
                {
                    return;
                }

                if (IsTransientStatus(response.StatusCode) && attempt < MaxTransientRetries)
                {
                    await DelayRetryAsync(attempt, cancellationToken);
                    continue;
                }

                response.EnsureSuccessStatusCode();
                return;
            }
            catch (Exception ex) when (IsTransientException(ex, cancellationToken) && attempt < MaxTransientRetries)
            {
                await DelayRetryAsync(attempt, cancellationToken);
            }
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

    private Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        HttpCompletionOption completionOption,
        CancellationToken cancellationToken
    ) => _httpClient.SendAsync(request, completionOption, cancellationToken);

    internal HttpRequestMessage CreateSignedRequest(HttpMethod method, string storageKey)
    {
        var now = _timeProvider.GetUtcNow();
        var amzDate = now.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var dateStamp = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var region = string.IsNullOrWhiteSpace(_options.Region) ? "auto" : _options.Region.Trim();

        var endpointUri = new Uri(_options.Endpoint.TrimEnd('/'));
        var basePath = endpointUri.AbsolutePath.TrimEnd('/');
        var host = _options.ForcePathStyle ? endpointUri.Authority : $"{_options.Bucket}.{endpointUri.Authority}";
        var encodedKey = EncodeObjectKey(storageKey);
        var canonicalUri = _options.ForcePathStyle ? $"{basePath}/{AwsEncode(_options.Bucket)}/{encodedKey}" : $"{basePath}/{encodedKey}";

        var canonicalHeaders = $"host:{host}\nx-amz-content-sha256:{UnsignedPayload}\nx-amz-date:{amzDate}\n";
        const string signedHeaders = "host;x-amz-content-sha256;x-amz-date";
        var canonicalRequest = $"{method.Method}\n{canonicalUri}\n\n{canonicalHeaders}\n{signedHeaders}\n{UnsignedPayload}";
        var canonicalHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)));

        var credentialScope = $"{dateStamp}/{region}/s3/aws4_request";
        var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{canonicalHash}";
        var signingKey = DeriveSigningKey(_options.SecretAccessKey, dateStamp, region, "s3");
        var signature = Convert.ToHexStringLower(HmacSha256(signingKey, stringToSign));

        var request = new HttpRequestMessage(method, new Uri($"{endpointUri.Scheme}://{host}{canonicalUri}"));
        request.Headers.Host = host;
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", UnsignedPayload);
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"AWS4-HMAC-SHA256 Credential={_options.AccessKeyId}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}"
        );

        return request;
    }

    private static string EncodeObjectKey(string objectKey) => string.Join('/', objectKey.TrimStart('/').Split('/').Select(AwsEncode));

    private static string AwsEncode(string value)
    {
        var sb = new StringBuilder(value.Length);
        foreach (var b in Encoding.UTF8.GetBytes(value))
        {
            if (
                b
                is (>= (byte)'A' and <= (byte)'Z')
                    or (>= (byte)'a' and <= (byte)'z')
                    or (>= (byte)'0' and <= (byte)'9')
                    or (byte)'-'
                    or (byte)'_'
                    or (byte)'.'
                    or (byte)'~'
            )
            {
                sb.Append((char)b);
            }
            else
            {
                sb.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return sb.ToString();
    }

    private static byte[] DeriveSigningKey(string secretKey, string dateStamp, string region, string service)
    {
        var kDate = HmacSha256(Encoding.UTF8.GetBytes("AWS4" + secretKey), dateStamp);
        var kRegion = HmacSha256(kDate, region);
        var kService = HmacSha256(kRegion, service);
        return HmacSha256(kService, "aws4_request");
    }

    private static byte[] HmacSha256(byte[] key, string data)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
    }

    private sealed class NonClosingStream(Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing) { }

        public override ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class HttpResponseStream(HttpResponseMessage response, Stream inner) : Stream
    {
        public override bool CanRead => inner.CanRead;
        public override bool CanSeek => inner.CanSeek;
        public override bool CanWrite => false;
        public override long Length => inner.Length;
        public override long Position
        {
            get => inner.Position;
            set => inner.Position = value;
        }

        public override void Flush() => inner.Flush();

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default) =>
            inner.ReadAsync(buffer, cancellationToken);

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            inner.ReadAsync(buffer, offset, count, cancellationToken);

        public override long Seek(long offset, SeekOrigin origin) => inner.Seek(offset, origin);

        public override void SetLength(long value) => inner.SetLength(value);

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
                response.Dispose();
            }

            base.Dispose(disposing);
        }

        public override async ValueTask DisposeAsync()
        {
            await inner.DisposeAsync();
            response.Dispose();
            await base.DisposeAsync();
        }
    }
}
