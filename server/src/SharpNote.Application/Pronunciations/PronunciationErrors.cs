using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Pronunciations;

public static class PronunciationErrors
{
    public static Error Disabled() =>
        Error.Validation("pronunciation.disabled", "English word pronunciation service is not enabled on this server.");

    public static Error InvalidWord() => Error.Validation("pronunciation.invalid_word", "Word must be a non-empty English word.");

    public static Error EmptyBatch() => Error.Validation("pronunciation.empty_batch", "At least one word is required.");

    public static Error BatchLimitExceeded(int maxBatchSize) =>
        Error.Validation("pronunciation.batch_limit_exceeded", $"At most {maxBatchSize} unique words can be looked up per batch.");

    public static Error NotFound(string word) => Error.NotFound("pronunciation.not_found", $"No pronunciation was found for '{word}'.");

    public static Error DailyLimitReached() =>
        new("pronunciation.daily_limit_reached", "Daily upstream dictionary quota has been reached.", ErrorKind.RateLimited);

    public static Error UpstreamFailed() =>
        Error.Unexpected("pronunciation.upstream_failed", "Failed to fetch pronunciation from the dictionary provider.");
}
