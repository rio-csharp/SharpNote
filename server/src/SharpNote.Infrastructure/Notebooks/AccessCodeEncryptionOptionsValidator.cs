using Microsoft.Extensions.Options;

namespace SharpNote.Infrastructure.Notebooks;

internal sealed class AccessCodeEncryptionOptionsValidator : IValidateOptions<AccessCodeEncryptionOptions>
{
    public ValidateOptionsResult Validate(string? name, AccessCodeEncryptionOptions options)
    {
        var failures = new List<string>();

        var hasValidKeyId = AccessCodeEncryptionOptions.IsValidKeyId(options.KeyId);
        if (!hasValidKeyId)
        {
            failures.Add($"'{AccessCodeEncryptionOptions.SectionName}:KeyId' is invalid.");
        }

        if (!AccessCodeEncryptionOptions.TryReadKey(options.Key, out _))
        {
            failures.Add(
                $"'{AccessCodeEncryptionOptions.SectionName}:Key' must be a base64-encoded {AccessCodeEncryptionOptions.KeyLength}-byte key."
            );
        }

        foreach (var (keyId, rawKey) in options.PreviousKeys)
        {
            if (!AccessCodeEncryptionOptions.IsValidKeyId(keyId) || !AccessCodeEncryptionOptions.TryReadKey(rawKey, out _))
            {
                failures.Add($"'{AccessCodeEncryptionOptions.SectionName}:PreviousKeys' contains an invalid entry.");
                break;
            }
        }

        if (hasValidKeyId && options.PreviousKeys.ContainsKey(options.KeyId))
        {
            failures.Add($"'{AccessCodeEncryptionOptions.SectionName}:PreviousKeys' must not collide with the active KeyId.");
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
