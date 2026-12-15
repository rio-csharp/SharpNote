using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Search;
using SharpNote.Host.ErrorHandling;
using SharpNote.Host.Hosting;

namespace SharpNote.Host.Controllers;

[ApiController]
[Route("api/search")]
public sealed class SearchController(ISender sender) : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    [ProducesResponseType<SearchNotesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public Task<ActionResult<SearchNotesResponse>> Search(
        [FromQuery(Name = "q")] string query,
        [FromQuery] Guid? notebookId = null,
        [FromQuery] bool includeArchived = false,
        [FromQuery] int limit = SearchNotesQuery.DefaultLimit,
        [FromHeader(Name = SharpNoteHeaders.NotebookAccessCode)] string? code = null,
        CancellationToken cancellationToken = default
    ) => sender.Send(new SearchNotesQuery(query, notebookId, code, includeArchived, limit), cancellationToken).ToActionResult(this);
}
