namespace SharpNote.Application.Common.Errors;

public enum ErrorKind
{
    Validation,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict,
    PayloadTooLarge,
    RateLimited,
    InsufficientStorage,
    ServiceUnavailable,
    Unexpected,
}
