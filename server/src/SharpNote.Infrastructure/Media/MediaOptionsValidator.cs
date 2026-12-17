using Microsoft.Extensions.Options;
using SharpNote.Application.Media;

namespace SharpNote.Infrastructure.Media;

internal sealed class MediaOptionsValidator : IValidateOptions<MediaOptions>
{
    public ValidateOptionsResult Validate(string? name, MediaOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.RootPath))
        {
            failures.Add("Media:RootPath is required.");
        }

        if (options.MaxTotalStorageBytes <= 0)
        {
            failures.Add("Media:MaxTotalStorageBytes must be positive.");
        }

        if (options.MaxFileSizeBytes <= 0)
        {
            failures.Add("Media:MaxFileSizeBytes must be positive.");
        }

        if (options.MaxTotalStorageBytes > 0 && options.MaxFileSizeBytes > options.MaxTotalStorageBytes)
        {
            failures.Add("Media:MaxFileSizeBytes cannot exceed Media:MaxTotalStorageBytes.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
