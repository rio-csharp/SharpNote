namespace SharpNote.Application.Common.Errors;

public static class CommonErrors
{
    public static readonly Error ConcurrencyConflict = Error.Conflict(
        "concurrency_conflict",
        "The resource was changed by another request. Reload it and try again."
    );
}
