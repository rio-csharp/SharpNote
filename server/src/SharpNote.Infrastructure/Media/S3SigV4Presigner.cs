using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Domain.Media;

namespace SharpNote.Infrastructure.Media;

internal sealed class S3SigV4Presigner(TimeProvider timeProvider) : IS3Presigner
{
    public string PresignPut(UserStorageConfig config, string secretAccessKey, string objectKey, string contentType, int expiresSeconds) =>
        Presign("PUT", config, secretAccessKey, objectKey, contentType, expiresSeconds);

    public string PresignGet(UserStorageConfig config, string secretAccessKey, string objectKey, int expiresSeconds) =>
        Presign("GET", config, secretAccessKey, objectKey, null, expiresSeconds);

    private string Presign(
        string method,
        UserStorageConfig config,
        string secretAccessKey,
        string objectKey,
        string? contentType,
        int expiresSeconds
    )
    {
        var now = timeProvider.GetUtcNow();
        var amzDate = now.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture);
        var dateStamp = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var region = string.IsNullOrWhiteSpace(config.Region) ? "auto" : config.Region.Trim();

        var endpointUri = new Uri(config.Endpoint.TrimEnd('/'));
        var host = config.ForcePathStyle ? endpointUri.Authority : $"{config.Bucket}.{endpointUri.Authority}";
        var encodedKey = EncodeObjectKey(objectKey);
        var canonicalUri = config.ForcePathStyle ? $"/{Uri.EscapeDataString(config.Bucket)}/{encodedKey}" : $"/{encodedKey}";

        var credentialScope = $"{dateStamp}/{region}/s3/aws4_request";
        var signedHeaders = string.IsNullOrEmpty(contentType) ? "host" : "content-type;host";

        var queryParams = new SortedDictionary<string, string>(StringComparer.Ordinal)
        {
            ["X-Amz-Algorithm"] = "AWS4-HMAC-SHA256",
            ["X-Amz-Credential"] = $"{config.AccessKeyId}/{credentialScope}",
            ["X-Amz-Date"] = amzDate,
            ["X-Amz-Expires"] = expiresSeconds.ToString(CultureInfo.InvariantCulture),
            ["X-Amz-SignedHeaders"] = signedHeaders,
        };

        var canonicalQueryString = string.Join('&', queryParams.Select(kv => $"{AwsEncode(kv.Key)}={AwsEncode(kv.Value)}"));

        var canonicalHeaders = string.IsNullOrEmpty(contentType) ? $"host:{host}\n" : $"content-type:{contentType}\nhost:{host}\n";

        var canonicalRequest = $"{method}\n{canonicalUri}\n{canonicalQueryString}\n{canonicalHeaders}\n{signedHeaders}\nUNSIGNED-PAYLOAD";
        var canonicalHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonicalRequest)));
        var stringToSign = $"AWS4-HMAC-SHA256\n{amzDate}\n{credentialScope}\n{canonicalHash}";

        var signingKey = DeriveSigningKey(secretAccessKey, dateStamp, region, "s3");
        var signature = Convert.ToHexStringLower(HmacSha256(signingKey, stringToSign));

        return $"{endpointUri.Scheme}://{host}{canonicalUri}?{canonicalQueryString}&X-Amz-Signature={signature}";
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
