using System.Net.Sockets;
using Microsoft.AspNetCore.Diagnostics;

namespace SharpNote.Host.ErrorHandling;

internal sealed class GlobalExceptionHandler(IProblemResponseWriter problemWriter, ILogger<GlobalExceptionHandler> logger)
    : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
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

        await problemWriter.WriteAsync(httpContext, ApiProblemDetails.ForStatusCode(StatusCodes.Status500InternalServerError, httpContext));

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
