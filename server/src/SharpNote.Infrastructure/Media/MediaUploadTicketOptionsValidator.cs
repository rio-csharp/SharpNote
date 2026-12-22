using Microsoft.Extensions.Options;

namespace SharpNote.Infrastructure.Media;

internal sealed class MediaUploadTicketOptionsValidator : IValidateOptions<MediaUploadTicketOptions>
{
    public ValidateOptionsResult Validate(string? name, MediaUploadTicketOptions options) =>
        MediaUploadTicketOptions.TryReadKey(options.Key, out _)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail(
                $"'{MediaUploadTicketOptions.SectionName}:Key' must be a base64-encoded {MediaUploadTicketOptions.KeyLength}-byte key."
            );
}
