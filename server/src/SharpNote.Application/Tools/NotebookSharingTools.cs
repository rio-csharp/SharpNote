using System.ComponentModel;
using SharpNote.Application.Ai;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.DisableNotebookAccessCode;
using SharpNote.Application.Notebooks.GetNotebookAccessCode;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Application.Notebooks.LeaveSharedNotebook;
using SharpNote.Application.Notebooks.ListNotebookShares;
using SharpNote.Application.Notebooks.RevokeNotebookShare;
using SharpNote.Application.Notebooks.ShareNotebook;

namespace SharpNote.Application.Tools;

[SharpNoteToolType]
public sealed class NotebookSharingTools(ISender sender, IToolScopeAccessor scopeAccessor)
{
    [SharpNoteTool(Name = "list_notebook_shares", ReadOnly = true, Idempotent = true, RequiredMode = AiPermissionMode.Manage)]
    [Description("List direct read-only recipients a notebook is shared with.")]
    public async Task<string> ListNotebookShares(Guid notebookId, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new ListNotebookSharesQuery(notebookId), cancellationToken));
    }

    [SharpNoteTool(Name = "share_notebook")]
    [Description("Grant immediate read-only access to a registered user by username.")]
    public async Task<string> ShareNotebook(Guid notebookId, string recipient, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapToJson(await sender.Send(new ShareNotebookCommand(notebookId, recipient), cancellationToken));
    }

    [SharpNoteTool(Name = "revoke_notebook_share", Destructive = true)]
    [Description("Revoke a user's direct read-only access to a notebook.")]
    public async Task<string> RevokeNotebookShare(Guid notebookId, string recipient, CancellationToken cancellationToken = default)
    {
        ToolExecution.RequireManageScope(scopeAccessor);
        return ToolExecution.UnwrapUnit(
            await sender.Send(new RevokeNotebookShareCommand(notebookId, recipient), cancellationToken),
            "Share revoked."
        );
    }

    [SharpNoteTool(Name = "leave_shared_notebook", Destructive = true, RequiredMode = AiPermissionMode.Write)]
    [Description("Leave a notebook that has been directly shared with the current user.")]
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
    [Description("Enable or regenerate a private notebook's read-only access code.")]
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
