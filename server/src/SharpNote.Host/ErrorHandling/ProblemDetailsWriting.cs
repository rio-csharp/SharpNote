using Microsoft.AspNetCore.Mvc;

namespace SharpNote.Host.ErrorHandling;

internal static class ProblemDetailsWriting
{
    public static async Task WriteAsync(HttpContext httpContext, ProblemDetails problem)
    {
        if (httpContext.Response.HasStarted)
        {
            return;
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        var written = await httpContext
            .RequestServices.GetRequiredService<IProblemDetailsService>()
            .TryWriteAsync(new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem });

        if (!written && !httpContext.Response.HasStarted)
        {
            await httpContext.Response.WriteAsJsonAsync(
                problem,
                options: null,
                contentType: "application/problem+json",
                cancellationToken: httpContext.RequestAborted
            );
        }
    }
}
