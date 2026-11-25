using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;

namespace SharpNote.Host.ErrorHandling;

internal static class ResultExtensions
{
    public static async Task<ActionResult<T>> ToActionResult<T>(this Task<Result<T>> operation, ControllerBase controller)
    {
        var result = await operation;

        return result.Error is { } error
            ? controller.ToProblem(error)
            : controller.Ok(result.Value);
    }

    public static async Task<IActionResult> ToActionResult(this Task<Result> operation, ControllerBase controller)
    {
        var result = await operation;

        return result.Error is { } error
            ? controller.ToProblem(error)
            : controller.NoContent();
    }

    public static ObjectResult ToProblem(this ControllerBase controller, Error error)
        => ToProblem(controller, ApiProblemDetails.ForError(error, controller.HttpContext));

    private static ObjectResult ToProblem(ControllerBase controller, ProblemDetails problem)
    {
        if (problem.Status == StatusCodes.Status401Unauthorized)
        {
            controller.Response.Headers[HeaderNames.WWWAuthenticate] = JwtBearerDefaults.AuthenticationScheme;
        }

        return new ObjectResult(problem)
        {
            StatusCode = problem.Status,
            ContentTypes = { "application/problem+json" },
        };
    }
}
