using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using SharpNote.Application.Common.Errors;
using System.Diagnostics;

namespace SharpNote.Host.ErrorHandling;

internal static class ApiProblemDetails
{
    public static ProblemDetails ForError(Error error, HttpContext httpContext)
    {
        var problem = ForStatusCode(StatusCodeFor(error.Kind), httpContext);

        problem.Detail = error.Message;
        problem.Extensions["code"] = error.Code;

        return problem;
    }

    public static ProblemDetails ForStatusCode(int statusCode, HttpContext httpContext)
        => new()
        {
            Status = statusCode,
            Title = ReasonPhrases.GetReasonPhrase(statusCode),
            Extensions =
            {
                ["code"] = CodeFor(statusCode),
                ["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier,
            },
        };

    public static ProblemDetails ForUnauthorized(string code, HttpContext httpContext)
    {
        var problem = ForStatusCode(StatusCodes.Status401Unauthorized, httpContext);
        problem.Extensions["code"] = code;

        return problem;
    }

    public static string CodeFor(int statusCode) => statusCode switch
    {
        StatusCodes.Status400BadRequest => "invalid_request",
        StatusCodes.Status401Unauthorized => "unauthorized",
        StatusCodes.Status403Forbidden => "forbidden",
        StatusCodes.Status404NotFound => "not_found",
        StatusCodes.Status405MethodNotAllowed => "method_not_allowed",
        StatusCodes.Status409Conflict => "conflict",
        StatusCodes.Status415UnsupportedMediaType => "unsupported_media_type",
        StatusCodes.Status429TooManyRequests => "too_many_requests",
        _ => "unexpected_error",
    };

    private static int StatusCodeFor(ErrorKind kind) => kind switch
    {
        ErrorKind.Validation => StatusCodes.Status400BadRequest,
        ErrorKind.Unauthorized => StatusCodes.Status401Unauthorized,
        ErrorKind.Forbidden => StatusCodes.Status403Forbidden,
        ErrorKind.NotFound => StatusCodes.Status404NotFound,
        ErrorKind.Conflict => StatusCodes.Status409Conflict,
        ErrorKind.RateLimited => StatusCodes.Status429TooManyRequests,
        _ => StatusCodes.Status500InternalServerError,
    };
}
