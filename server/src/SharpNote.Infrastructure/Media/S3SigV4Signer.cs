using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SharpNote.Application.Media;

namespace SharpNote.Infrastructure.Media;

internal sealed class S3SigV4Signer(MediaOptions options, TimeProvider timeProvider)
{
    private const string UnsignedPayload = "UNSIGNED-PAYLOAD";

    public HttpRequestMessage CreateSignedRequest(HttpMethod method, string storageKey)
    {
        var now = timeProvider.GetUtcNow();
        var amzDate = now.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var dateStamp = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var region = string.IsNullOrWhiteSpace(options.Region) ? "auto" : options.Region.Trim();

        var endpointUri = new Uri(options.Endpoint.TrimEnd('/'));
        var basePath = endpointUri.AbsolutePath.TrimEnd('/');
        var host = options.ForcePathStyle ? endpointUri.Authority : $"{options.Bucket}.{endpointUri.Authority}";
        var encodedKey = EncodeObjectKey(storageKey);
        var canonicalUri = options.ForcePathStyle ? $"{basePath}/{AwsEncode(options.Bucket)}/{encodedKey}" : $"{basePath}/{encodedKey}";

        var canonicalHeaders = $"host:{host}\nx-amz-content-sha256:{UnsignedPayload}\nx-amz-date:{amzDate}\n";
        const string signedHeaders = "host;x-amz-content-sha256;x-amz-date";
        var canonicalRequest = $"{method.Method}\n{canonicalUri}\n\n{canonicalHeaders}\n{signedHeaders}\n{UnsignedPayload}";
        var canonicalHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)));

        var credentialScope = $"{dateStamp}/{region}/s3/aws4_request";
        var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{canonicalHash}";
        var signingKey = DeriveSigningKey(options.SecretAccessKey, dateStamp, region, "s3");
        var signature = Convert.ToHexStringLower(HmacSha256(signingKey, stringToSign));

        var request = new HttpRequestMessage(method, new Uri($"{endpointUri.Scheme}://{host}{canonicalUri}"));
        request.Headers.Host = host;
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", UnsignedPayload);
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation(
            "Authorization",
            $"AWS4-HMAC-SHA256 Credential={options.AccessKeyId}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}"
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
}
