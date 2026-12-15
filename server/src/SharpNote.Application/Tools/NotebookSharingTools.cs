using System.ComponentModel;
using SharpNote.Application.Ai;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.AcceptNotebookInvitation;
using SharpNote.Application.Notebooks.DeclineNotebookInvitation;
using SharpNote.Application.Notebooks.DisableNotebookAccessCode;
using SharpNote.Application.Notebooks.GetNotebookAccessCode;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Application.Notebooks.LeaveSharedNotebook;
using SharpNote.Application.Notebooks.ListNotebookInvitations;
using SharpNote.Application.Notebooks.ListNotebookShares;
using SharpNote.Application.Notebooks.RevokeNotebookShare;
using SharpNote.Application.Notebooks.ShareNotebook;

namespace SharpNote.Application.Tools;

[SharpNoteToolType]
public sealed class NotebookSharingTools(ISender sender, IToolScopeAccessor scopeAccessor)
{
    [SharpNoteTool(Name = "list_notebook_shares", ReadOnly = true, Idempotent = true, RequiredMode = AiPermissionMode.Manage)]
    [Description("List members a notebook is shared with.")]
    public async Task<string> ListNotebookShares(Guid notebookId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new ListNotebookSharesQuery(notebookId), cancellationToken));
    }

    [SharpNoteTool(Name = "share_notebook")]
    [Description("Share a notebook with another user by username or email with role 'read', 'write', or 'manage'.")]
    public async Task<string> ShareNotebook(Guid notebookId, string recipient, string role, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new ShareNotebookCommand(notebookId, recipient, role), cancellationToken));
    }

    [SharpNoteTool(Name = "revoke_notebook_share", Destructive = true)]
    [Description("Revoke a user's shared access to a notebook.")]
    public async Task<string> RevokeNotebookShare(Guid notebookId, string recipient, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapUnit(
            await sender.Send(new RevokeNotebookShareCommand(notebookId, recipient), cancellationToken),
            "Share revoked."
        );
    }

    [SharpNoteTool(Name = "list_notebook_invitations", ReadOnly = true, Idempotent = true)]
    [Description("List pending notebook share invitations for the current user.")]
    public async Task<string> ListNotebookInvitations(CancellationToken cancellationToken = default) =>
        ToolExecution.UnwrapToJson(await sender.Send(new ListNotebookInvitationsQuery(), cancellationToken));

    [SharpNoteTool(Name = "accept_notebook_invitation", RequiredMode = AiPermissionMode.Write)]
    [Description("Accept a pending notebook share invitation.")]
    public async Task<string> AcceptNotebookInvitation(Guid notebookId, Guid invitationId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapUnit(
            await sender.Send(new AcceptNotebookInvitationCommand(notebookId, invitationId), cancellationToken),
            "Invitation accepted."
        );
    }

    [SharpNoteTool(Name = "decline_notebook_invitation", Destructive = true, RequiredMode = AiPermissionMode.Write)]
    [Description("Decline a pending notebook share invitation.")]
    public async Task<string> DeclineNotebookInvitation(Guid notebookId, Guid invitationId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapUnit(
            await sender.Send(new DeclineNotebookInvitationCommand(notebookId, invitationId), cancellationToken),
            "Invitation declined."
        );
    }

    [SharpNoteTool(Name = "leave_shared_notebook", Destructive = true, RequiredMode = AiPermissionMode.Write)]
    [Description("Leave a notebook that has been shared with the current user.")]
    public async Task<string> LeaveSharedNotebook(Guid notebookId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireWriteScope(scopeAccessor);
        return ToolExecution.UnwrapUnit(
            await sender.Send(new LeaveSharedNotebookCommand(notebookId), cancellationToken),
            "Left shared notebook."
        );
    }

    [SharpNoteTool(Name = "get_notebook_access_code", ReadOnly = true, Idempotent = true, RequiredMode = AiPermissionMode.Manage)]
    [Description("Get a notebook's access code status and current code if enabled.")]
    public async Task<string> GetNotebookAccessCode(Guid notebookId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new GetNotebookAccessCodeQuery(notebookId), cancellationToken));
    }

    [SharpNoteTool(Name = "issue_notebook_access_code")]
    [Description("Enable or regenerate a notebook's read-only access code.")]
    public async Task<string> IssueNotebookAccessCode(Guid notebookId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new IssueNotebookAccessCodeCommand(notebookId), cancellationToken));
    }

    [SharpNoteTool(Name = "disable_notebook_access_code", Destructive = true)]
    [Description("Disable a notebook's access code.")]
    public async Task<string> DisableNotebookAccessCode(Guid notebookId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapUnit(
            await sender.Send(new DisableNotebookAccessCodeCommand(notebookId), cancellationToken),
            "Access code disabled."
        );
    }
}
