using Microsoft.Extensions.Options;
using SharpNote.Application.Ai;

namespace SharpNote.Infrastructure.Ai;

internal sealed class AiOptionsValidator : IValidateOptions<AiOptions>
{
    public ValidateOptionsResult Validate(string? name, AiOptions options)
    {
        if (options.MaxToolIterations <= 0)
            return ValidateOptionsResult.Fail("'AI:MaxToolIterations' must be positive.");

        if (options.CompactThresholdTokens < 0)
            return ValidateOptionsResult.Fail("'AI:CompactThresholdTokens' cannot be negative.");

        if (options.MaxOutputTokens < 0)
            return ValidateOptionsResult.Fail("'AI:MaxOutputTokens' cannot be negative.");

        if (!string.IsNullOrWhiteSpace(options.BaseUrl) && !Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out _))
            return ValidateOptionsResult.Fail("'AI:BaseUrl' must be a valid absolute URI when provided.");

        return ValidateOptionsResult.Success;
    }
}
