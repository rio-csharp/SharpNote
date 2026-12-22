namespace SharpNote.Application.Common.Errors;

public sealed record Error(string Code, string Message, ErrorKind Kind)
{
    public static Error Validation(string code, string message) => new(code, message, ErrorKind.Validation);

    public static Error Unauthorized(string code, string message) => new(code, message, ErrorKind.Unauthorized);

    public static Error Forbidden(string code, string message) => new(code, message, ErrorKind.Forbidden);

    public static Error NotFound(string code, string message) => new(code, message, ErrorKind.NotFound);

    public static Error Conflict(string code, string message) => new(code, message, ErrorKind.Conflict);

    public static Error PayloadTooLarge(string code, string message) => new(code, message, ErrorKind.PayloadTooLarge);

    public static Error InsufficientStorage(string code, string message) => new(code, message, ErrorKind.InsufficientStorage);

    public static Error ServiceUnavailable(string code, string message) => new(code, message, ErrorKind.ServiceUnavailable);

    public static Error Unexpected(string code, string message) => new(code, message, ErrorKind.Unexpected);
}
