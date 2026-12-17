using Microsoft.Extensions.Options;
using SharpNote.Application.Pronunciations;

namespace SharpNote.Infrastructure.Pronunciations;

internal sealed class PronunciationOptionsValidator : IValidateOptions<PronunciationOptions>
{
    public ValidateOptionsResult Validate(string? name, PronunciationOptions options)
    {
        var failures = new List<string>();

        if (options.DailyLimit <= 0)
        {
            failures.Add("Pronunciation:DailyLimit must be positive.");
        }

        if (options.NotFoundCacheDays < 0)
        {
            failures.Add("Pronunciation:NotFoundCacheDays cannot be negative.");
        }

        if (options.Enabled)
        {
            if (!string.Equals(options.Provider, "MerriamWebster", StringComparison.OrdinalIgnoreCase))
            {
                failures.Add("Pronunciation:Provider must be 'MerriamWebster'.");
            }

            if (string.IsNullOrWhiteSpace(options.ApiKey))
            {
                failures.Add("Pronunciation:ApiKey is required when Pronunciation:Enabled is true.");
            }

            if (options.Dictionary is not ("collegiate" or "learners"))
            {
                failures.Add("Pronunciation:Dictionary must be 'collegiate' or 'learners'.");
            }
        }

        return failures.Count > 0 ? ValidateOptionsResult.Fail(failures) : ValidateOptionsResult.Success;
    }
}
