using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pronunciations;
using SharpNote.Application.Pronunciations.GetWordPronunciation;
using SharpNote.Application.Pronunciations.GetWordPronunciationAudio;
using SharpNote.Host.ErrorHandling;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/pronunciations")]
[Tags("Pronunciations")]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status429TooManyRequests)]
[ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
public sealed class PronunciationsController(ISender sender) : ControllerBase
{
    [HttpGet("{word}")]
    [AllowAnonymous]
    [ProducesResponseType<WordPronunciationResponse>(StatusCodes.Status200OK)]
    public async Task<ActionResult<WordPronunciationResponse>> Get(string word, CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetWordPronunciationQuery(word), cancellationToken);
        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        Response.Headers[HeaderNames.CacheControl] = "public, max-age=86400";
        return Ok(result.Value);
    }

    [HttpGet("{word}/audio")]
    [AllowAnonymous]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status206PartialContent)]
    [ProducesResponseType(StatusCodes.Status304NotModified)]
    public async Task<IActionResult> Audio(string word, CancellationToken cancellationToken = default)
    {
        var result = await sender.Send(new GetWordPronunciationAudioQuery(word), cancellationToken);
        if (result.Error is { } error)
        {
            return this.ToProblem(error);
        }

        var audio = result.Value!;
        Response.Headers[HeaderNames.CacheControl] = "public, max-age=31536000, immutable";
        var entityTag = new EntityTagHeaderValue($"\"{audio.Sha256}\"");
        return File(audio.Content, audio.ContentType, enableRangeProcessing: true, lastModified: null, entityTag: entityTag);
    }
}
