using Microsoft.Extensions.Options;
using SharpNote.Application.Media;

namespace SharpNote.Infrastructure.Media;

internal sealed class MediaOptionsValidator : IValidateOptions<MediaOptions>
{
    public ValidateOptionsResult Validate(string? name, MediaOptions options)
    {
        var failures = new List<string>();

        if (
            string.IsNullOrWhiteSpace(options.Endpoint)
            || !Uri.TryCreate(options.Endpoint.Trim(), UriKind.Absolute, out var endpointUri)
            || (endpointUri.Scheme != Uri.UriSchemeHttps && endpointUri.Scheme != Uri.UriSchemeHttp)
            || !string.IsNullOrEmpty(endpointUri.Query)
            || !string.IsNullOrEmpty(endpointUri.Fragment)
        )
        {
            failures.Add("Media:Endpoint must be an absolute http(s) URL without query or fragment.");
        }

        if (string.IsNullOrWhiteSpace(options.Bucket))
        {
            failures.Add("Media:Bucket is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Region))
        {
            failures.Add("Media:Region is required.");
        }

        if (string.IsNullOrWhiteSpace(options.AccessKeyId))
        {
            failures.Add("Media:AccessKeyId is required.");
        }

        if (string.IsNullOrWhiteSpace(options.SecretAccessKey))
        {
            failures.Add("Media:SecretAccessKey is required.");
        }

        if (options.MaxTotalStorageBytes <= 0)
        {
            failures.Add("Media:MaxTotalStorageBytes must be positive.");
        }

        if (options.MaxFileSizeBytes <= 0)
        {
            failures.Add("Media:MaxFileSizeBytes must be positive.");
        }

        if (options.DailyUploadLimitBytes < 0)
        {
            failures.Add("Media:DailyUploadLimitBytes cannot be negative.");
        }

        if (options.MaxTotalStorageBytes > 0 && options.MaxFileSizeBytes > options.MaxTotalStorageBytes)
        {
            failures.Add("Media:MaxFileSizeBytes cannot exceed Media:MaxTotalStorageBytes.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
