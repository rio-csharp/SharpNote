using Microsoft.Extensions.Options;

namespace SharpNote.Infrastructure.Notebooks;

internal sealed class AccessCodeEncryptionOptionsValidator : IValidateOptions<AccessCodeEncryptionOptions>
{
    public ValidateOptionsResult Validate(string? name, AccessCodeEncryptionOptions options)
    {
        var failures = new List<string>();

        if (!AccessCodeEncryptionOptions.IsValidKeyId(options.KeyId))
        {
            failures.Add($"'{AccessCodeEncryptionOptions.SectionName}:KeyId' is invalid.");
        }

        if (!AccessCodeEncryptionOptions.TryReadKey(options.Key, out _))
        {
            failures.Add(
                $"'{AccessCodeEncryptionOptions.SectionName}:Key' must be a base64-encoded {AccessCodeEncryptionOptions.KeyLength}-byte key."
            );
        }

        if (
            options.PreviousKeys.Any(entry =>
                !AccessCodeEncryptionOptions.IsValidKeyId(entry.Key) || !AccessCodeEncryptionOptions.TryReadKey(entry.Value, out _)
            )
        )
        {
            failures.Add($"'{AccessCodeEncryptionOptions.SectionName}:PreviousKeys' contains an invalid entry.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
