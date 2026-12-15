using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Application.Ai;
using SharpNote.Application.Common.Errors;
using SharpNote.Host.Authentication;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Ai;

[ApiController]
[Route("api/ai")]
[Authorize]
[EnableRateLimiting(RateLimiterExtensions.AiPolicy)]
public sealed class AiController(AiChatService chat, ILogger<AiController> logger) : ControllerBase
{
    [HttpPost("chat/stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Stream([FromBody] AiChatRequest request, CancellationToken cancellationToken)
    {
        var validationError = ValidateRequest(request, out var mode);
        if (validationError is not null)
        {
            return this.ToProblem(Error.Validation("invalid_request", validationError));
        }

        if (!chat.IsConfigured)
        {
            var problem = ApiProblemDetails.ForStatusCode(StatusCodes.Status503ServiceUnavailable, HttpContext);
            problem.Detail = "AI is not configured.";
            return new ObjectResult(problem)
            {
                StatusCode = StatusCodes.Status503ServiceUnavailable,
                ContentTypes = { "application/problem+json" },
            };
        }

        HttpToolScopeAccessor.SetAiPermissionMode(HttpContext, mode);

        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Append("X-Accel-Buffering", "no");

        try
        {
            await foreach (var item in chat.StreamAsync(request.Messages, request.PageId, mode, cancellationToken))
            {
                await WriteSseEventAsync(item.Type, item.Data, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { }
        catch (AiChatException exception)
        {
            if (!HttpContext.RequestAborted.IsCancellationRequested)
            {
                await WriteSseEventAsync("run.failed", new { message = exception.Message }, CancellationToken.None);
            }
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "AI chat stream failed unexpectedly.");
            if (!HttpContext.RequestAborted.IsCancellationRequested)
            {
                await WriteSseEventAsync(
                    "run.failed",
                    new { message = "An unexpected error occurred while generating a response." },
                    CancellationToken.None
                );
            }
        }

        return new EmptyResult();
    }

    private async Task WriteSseEventAsync(string type, object? data, CancellationToken cancellationToken)
    {
        await Response.WriteAsync($"event: {type}\ndata: {JsonSerializer.Serialize(data)}\n\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }

    private static string? ValidateRequest(AiChatRequest? request, out AiPermissionMode mode)
    {
        mode = AiPermissionMode.Read;
        if (request?.Messages is null || request.Messages.Count == 0)
            return "At least one message is required.";
        if (request.Messages.Count > AiChatService.MaxMessages)
            return $"A maximum of {AiChatService.MaxMessages} messages is allowed per request.";
        if (!AiPermissionModes.TryParse(request.Mode, out mode))
            return "Invalid AI mode. Allowed values are 'read', 'write', and 'manage'.";

        for (var i = 0; i < request.Messages.Count; i++)
        {
            var message = request.Messages[i];
            if (message is null)
                return $"Message at index {i} cannot be null.";
            var role = message.Role?.Trim();
            if (
                role is null
                || (
                    !role.Equals("user", StringComparison.OrdinalIgnoreCase)
                    && !role.Equals("assistant", StringComparison.OrdinalIgnoreCase)
                )
            )
                return $"Message at index {i} has an invalid role. Only 'user' and 'assistant' are allowed.";
            if (string.IsNullOrWhiteSpace(message.Content))
                return $"Message at index {i} content cannot be empty.";
            if (message.Content.Length > AiChatService.MaxMessageLength)
                return $"Message at index {i} exceeds the maximum length of {AiChatService.MaxMessageLength} characters.";
        }

        return null;
    }
}
