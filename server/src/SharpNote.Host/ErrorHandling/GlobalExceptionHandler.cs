using System.Net.Sockets;
using Microsoft.AspNetCore.Diagnostics;

namespace SharpNote.Host.ErrorHandling;

/// <remarks>
/// Only failures that no code path anticipated reach this handler, so everything here answers a 500.
/// Expected outcomes, including conflicts and constraint races, are translated into an error and a
/// problem response by the feature that owns them; if one shows up here it is a bug, not a 409.
/// </remarks>
internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        // A client that hangs up is not a failure of this request: it just keeps the 500 log honest.
        if (httpContext.RequestAborted.IsCancellationRequested && IsClientDisconnect(exception))
        {
            if (!httpContext.Response.HasStarted)
            {
                httpContext.Response.StatusCode = 499;
            }

            logger.LogDebug(exception, "Request aborted by the client.");
            return true;
        }

        logger.LogError(
            exception,
            "Unhandled exception while processing {Method} {Path}",
            httpContext.Request.Method,
            httpContext.Request.Path
        );

        await ProblemDetailsWriting.WriteAsync(
            httpContext,
            ApiProblemDetails.ForStatusCode(StatusCodes.Status500InternalServerError, httpContext)
        );

        return true;
    }

    private static bool IsClientDisconnect(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is OperationCanceledException or SocketException or IOException)
            {
                return true;
            }
        }
        return false;
    }
}
