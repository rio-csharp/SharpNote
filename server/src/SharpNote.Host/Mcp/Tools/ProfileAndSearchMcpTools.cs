using System.ComponentModel;
using MediatR;
using ModelContextProtocol.Server;
using SharpNote.Application.Auth.Profile;
using SharpNote.Application.Search;

namespace SharpNote.Host.Mcp.Tools;

[McpServerToolType]
public sealed class ProfileAndSearchMcpTools(ISender sender)
{
    [McpServerTool(Name = "get_current_user", ReadOnly = true, Idempotent = true)]
    [Description("Get the authenticated SharpNote user's profile (id, userName, displayName, email).")]
    public async Task<string> GetCurrentUser(CancellationToken cancellationToken) =>
        McpExecution.UnwrapToJson(await sender.Send(new GetCurrentUserQuery(), cancellationToken));

    [McpServerTool(Name = "search_notes", ReadOnly = true, Idempotent = true)]
    [Description("Full-text search across accessible SharpNote page titles and block content.")]
    public async Task<string> SearchNotes(
        [Description("Search query text.")] string query,
        [Description("Optional notebook ID to scope the search.")] Guid? notebookId = null,
        [Description("Whether to include archived pages.")] bool includeArchived = false,
        [Description("Maximum number of results to return (default 20).")] int limit = SearchNotesQuery.DefaultLimit,
        [Description("Optional access code for a private notebook.")] string? accessCode = null,
        CancellationToken cancellationToken = default
    ) =>
        McpExecution.UnwrapToJson(
            await sender.Send(new SearchNotesQuery(query, notebookId, accessCode, includeArchived, limit), cancellationToken)
        );
}
