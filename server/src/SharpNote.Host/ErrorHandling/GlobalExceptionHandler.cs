using Microsoft.AspNetCore.Diagnostics;
using System.Net.Sockets;

namespace SharpNote.Host.ErrorHandling;

internal sealed class GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        if (httpContext.RequestAborted.IsCancellationRequested && IsClientDisconnect(exception))
        {
            logger.LogDebug(exception, "Request aborted by the client.");
            return true;
        }

        logger.LogError(exception, "Unhandled exception while processing {Method} {Path}", httpContext.Request.Method, httpContext.Request.Path);

        httpContext.Response.StatusCode = StatusCodes.Status500InternalServerError;

        var problemDetails = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
        };

        await httpContext.RequestServices
            .GetRequiredService<IProblemDetailsService>()
            .TryWriteAsync(problemDetails);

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
