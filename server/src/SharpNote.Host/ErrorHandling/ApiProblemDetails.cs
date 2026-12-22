using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using SharpNote.Application.Common.Errors;

namespace SharpNote.Host.ErrorHandling;

internal static class ApiProblemDetails
{
    public static ProblemDetails ForError(Error error, HttpContext httpContext)
    {
        var problem = ForStatusCode(StatusCodeFor(error.Kind), httpContext);

        problem.Type = $"urn:sharpnote:error:{error.Code}";
        problem.Detail = error.Message;
        problem.Extensions["code"] = error.Code;

        return problem;
    }

    public static ProblemDetails ForStatusCode(int statusCode, HttpContext httpContext)
    {
        var code = CodeFor(statusCode);
        return new()
        {
            Type = $"urn:sharpnote:error:{code}",
            Status = statusCode,
            Title = ReasonPhrases.GetReasonPhrase(statusCode),
            Extensions = { ["code"] = code, ["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier },
        };
    }

    public static ProblemDetails ForUnauthorized(string code, HttpContext httpContext)
    {
        var problem = ForStatusCode(StatusCodes.Status401Unauthorized, httpContext);
        problem.Type = $"urn:sharpnote:error:{code}";
        problem.Extensions["code"] = code;

        return problem;
    }

    public static string CodeFor(int statusCode) =>
        statusCode switch
        {
            StatusCodes.Status400BadRequest => "invalid_request",
            StatusCodes.Status401Unauthorized => "unauthorized",
            StatusCodes.Status403Forbidden => "forbidden",
            StatusCodes.Status404NotFound => "not_found",
            StatusCodes.Status405MethodNotAllowed => "method_not_allowed",
            StatusCodes.Status409Conflict => "conflict",
            StatusCodes.Status413PayloadTooLarge => "payload_too_large",
            StatusCodes.Status415UnsupportedMediaType => "unsupported_media_type",
            StatusCodes.Status429TooManyRequests => "too_many_requests",
            StatusCodes.Status503ServiceUnavailable => "service_unavailable",
            StatusCodes.Status507InsufficientStorage => "insufficient_storage",
            _ => "unexpected_error",
        };

    private static int StatusCodeFor(ErrorKind kind) =>
        kind switch
        {
            ErrorKind.Validation => StatusCodes.Status400BadRequest,
            ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
            ErrorKind.NotFound => StatusCodes.Status404NotFound,
            ErrorKind.Conflict => StatusCodes.Status409Conflict,
            ErrorKind.PayloadTooLarge => StatusCodes.Status413PayloadTooLarge,
            ErrorKind.RateLimited => StatusCodes.Status429TooManyRequests,
            ErrorKind.InsufficientStorage => StatusCodes.Status507InsufficientStorage,
            ErrorKind.ServiceUnavailable => StatusCodes.Status503ServiceUnavailable,
            _ => StatusCodes.Status500InternalServerError,
        };
}
