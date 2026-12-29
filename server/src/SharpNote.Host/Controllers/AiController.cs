using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SharpNote.Application.Ai;
using SharpNote.Application.Common.Errors;
using SharpNote.Host.Authentication;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api")]
[Tags("AI")]
[Authorize]
public sealed class AiController(AiChatService chat, ILogger<AiController> logger) : ControllerBase
{
    private static readonly JsonSerializerOptions SseJsonOptions = new(JsonSerializerDefaults.Web);

    [HttpGet("notebooks/{notebookId:guid}/ai/sessions")]
    [ProducesResponseType<IReadOnlyList<AiSessionSummaryResponse>>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<IReadOnlyList<AiSessionSummaryResponse>>> ListSessions(Guid notebookId, CancellationToken cancellationToken) =>
        chat.ListSessionsAsync(notebookId, cancellationToken).ToActionResult(this);

    [HttpGet("ai/sessions/{sessionId:guid}")]
    [ProducesResponseType<AiSessionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<AiSessionDetailResponse>> GetSession(Guid sessionId, CancellationToken cancellationToken) =>
        chat.GetSessionAsync(sessionId, cancellationToken).ToActionResult(this);

    [HttpPut("ai/sessions/{sessionId:guid}/title")]
    [ProducesResponseType<AiSessionSummaryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public Task<ActionResult<AiSessionSummaryResponse>> RenameSession(
        Guid sessionId,
        [FromBody] AiRenameSessionRequest request,
        CancellationToken cancellationToken
    ) => chat.RenameSessionAsync(sessionId, request?.Title, cancellationToken).ToActionResult(this);

    [HttpDelete("ai/sessions/{sessionId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<IActionResult> DeleteSession(Guid sessionId, CancellationToken cancellationToken) =>
        chat.DeleteSessionAsync(sessionId, cancellationToken).ToActionResult(this);

    [HttpPost("notebooks/{notebookId:guid}/ai/sessions/{sessionId:guid}/compact")]
    [EnableRateLimiting(RateLimiterExtensions.AiPolicy)]
    [ProducesResponseType<AiSessionDetailResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public async Task<ActionResult<AiSessionDetailResponse>> CompactSession(
        Guid notebookId,
        Guid sessionId,
        CancellationToken cancellationToken
    )
    {
        if (!chat.IsConfigured)
            return ServiceUnavailableProblem("AI is not configured.");

        return await chat.CompactSessionAsync(notebookId, sessionId, cancellationToken).ToActionResult(this);
    }

    [HttpPost("ai/chat/stream")]
    [EnableRateLimiting(RateLimiterExtensions.AiPolicy)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict, "application/problem+json")]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status503ServiceUnavailable, "application/problem+json")]
    public async Task<IActionResult> Stream([FromBody] AiChatRequest request, CancellationToken cancellationToken)
    {
        if (request is null)
            return this.ToProblem(Error.Validation("invalid_request", "Request body is required."));

        var validated = AiChatService.ValidateStreamRequest(
            request.NotebookId,
            request.SessionId,
            request.PageId,
            request.Content,
            request.Mode
        );
        if (validated.Error is not null)
            return this.ToProblem(validated.Error);

        if (!chat.IsConfigured)
            return ServiceUnavailableProblem("AI is not configured.");

        var streamRequest = validated.Value!;
        var prepared = await chat.PrepareStreamAsync(streamRequest.NotebookId, streamRequest.SessionId, cancellationToken);
        if (prepared.Error is not null)
            return this.ToProblem(prepared.Error);

        HttpToolScopeAccessor.SetAiPermissionMode(HttpContext, streamRequest.Mode);

        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream";
        Response.Headers.CacheControl = "no-cache";
        Response.Headers.Append("X-Accel-Buffering", "no");

        try
        {
            await foreach (
                var item in chat.StreamPreparedMessageAsync(
                    prepared.Value!,
                    streamRequest.Content,
                    streamRequest.PageId,
                    streamRequest.Mode,
                    cancellationToken
                )
            )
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

    private ObjectResult ServiceUnavailableProblem(string detail)
    {
        var problem = ApiProblemDetails.ForStatusCode(StatusCodes.Status503ServiceUnavailable, HttpContext);
        problem.Detail = detail;
        return new ObjectResult(problem)
        {
            StatusCode = StatusCodes.Status503ServiceUnavailable,
            ContentTypes = { "application/problem+json" },
        };
    }

    private async Task WriteSseEventAsync(string type, object? data, CancellationToken cancellationToken)
    {
        await Response.WriteAsync($"event: {type}\ndata: {JsonSerializer.Serialize(data, SseJsonOptions)}\n\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }
}
