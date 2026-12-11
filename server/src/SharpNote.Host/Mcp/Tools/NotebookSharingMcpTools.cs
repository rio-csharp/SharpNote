using System.ComponentModel;
using MediatR;
using ModelContextProtocol.Server;
using SharpNote.Application.Notebooks.AcceptNotebookInvitation;
using SharpNote.Application.Notebooks.DisableNotebookAccessCode;
using SharpNote.Application.Notebooks.GetNotebookAccessCode;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Application.Notebooks.ListNotebookInvitations;
using SharpNote.Application.Notebooks.ListNotebookShares;
using SharpNote.Application.Notebooks.RevokeNotebookShare;
using SharpNote.Application.Notebooks.ShareNotebook;

namespace SharpNote.Host.Mcp.Tools;

[McpServerToolType]
public sealed class NotebookSharingMcpTools(ISender sender, IHttpContextAccessor httpContextAccessor)
{
    [McpServerTool(Name = "list_notebook_shares", ReadOnly = true, Idempotent = true)]
    [Description("List members a notebook is shared with.")]
    public async Task<string> ListNotebookShares(Guid notebookId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new ListNotebookSharesQuery(notebookId), cancellationToken));
    }

    [McpServerTool(Name = "share_notebook")]
    [Description("Share a notebook with another user by username or email with role 'read', 'write', or 'manage'.")]
    public async Task<string> ShareNotebook(Guid notebookId, string recipient, string role, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new ShareNotebookCommand(notebookId, recipient, role), cancellationToken));
    }

    [McpServerTool(Name = "revoke_notebook_share", Destructive = true)]
    [Description("Revoke a user's shared access to a notebook.")]
    public async Task<string> RevokeNotebookShare(Guid notebookId, string recipient, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapUnit(
            await sender.Send(new RevokeNotebookShareCommand(notebookId, recipient), cancellationToken),
            "Share revoked."
        );
    }

    [McpServerTool(Name = "list_notebook_invitations", ReadOnly = true, Idempotent = true)]
    [Description("List pending notebook share invitations for the current user.")]
    public async Task<string> ListNotebookInvitations(CancellationToken cancellationToken = default) =>
        McpExecution.UnwrapToJson(await sender.Send(new ListNotebookInvitationsQuery(), cancellationToken));

    [McpServerTool(Name = "accept_notebook_invitation")]
    [Description("Accept a pending notebook share invitation.")]
    public async Task<string> AcceptNotebookInvitation(Guid notebookId, Guid invitationId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireWriteScope(httpContextAccessor);
        return McpExecution.UnwrapUnit(
            await sender.Send(new AcceptNotebookInvitationCommand(notebookId, invitationId), cancellationToken),
            "Invitation accepted."
        );
    }

    [McpServerTool(Name = "get_notebook_access_code", ReadOnly = true, Idempotent = true)]
    [Description("Get a notebook's access code status and current code if enabled.")]
    public async Task<string> GetNotebookAccessCode(Guid notebookId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new GetNotebookAccessCodeQuery(notebookId), cancellationToken));
    }

    [McpServerTool(Name = "issue_notebook_access_code")]
    [Description("Enable or regenerate a notebook's read-only access code.")]
    public async Task<string> IssueNotebookAccessCode(Guid notebookId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapToJson(await sender.Send(new IssueNotebookAccessCodeCommand(notebookId), cancellationToken));
    }

    [McpServerTool(Name = "disable_notebook_access_code", Destructive = true)]
    [Description("Disable a notebook's access code.")]
    public async Task<string> DisableNotebookAccessCode(Guid notebookId, CancellationToken cancellationToken = default)
    {
        McpExecution.RequireManageScope(httpContextAccessor);
        return McpExecution.UnwrapUnit(
            await sender.Send(new DisableNotebookAccessCodeCommand(notebookId), cancellationToken),
            "Access code disabled."
        );
    }
}
