using Microsoft.AspNetCore.Mvc;

namespace SharpNote.Host.ErrorHandling;

internal interface IProblemResponseWriter
{
    Task WriteAsync(HttpContext httpContext, ProblemDetails problem);
}

internal sealed class ProblemResponseWriter(IProblemDetailsService problemDetailsService) : IProblemResponseWriter
{
    public async Task WriteAsync(HttpContext httpContext, ProblemDetails problem)
    {
        if (httpContext.Response.HasStarted)
        {
            return;
        }

        httpContext.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;

        var written = await problemDetailsService.TryWriteAsync(
            new ProblemDetailsContext { HttpContext = httpContext, ProblemDetails = problem }
        );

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
