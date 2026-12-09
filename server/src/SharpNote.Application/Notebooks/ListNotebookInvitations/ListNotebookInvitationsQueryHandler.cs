using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.ListNotebookInvitations;

public sealed class ListNotebookInvitationsQueryHandler(ICurrentUserService currentUser, INotebookShareReadStore shareReadStore)
    : IQueryHandler<ListNotebookInvitationsQuery, Result<IReadOnlyList<NotebookInvitationResponse>>>
{
    public async Task<Result<IReadOnlyList<NotebookInvitationResponse>>> Handle(
        ListNotebookInvitationsQuery query,
        CancellationToken cancellationToken
    )
    {
        var recipient = await currentUser.RequireAsync(cancellationToken);
        if (!recipient.IsSuccess)
        {
            return recipient.Error;
        }

        var user = recipient.Value!;
        var invitations = await shareReadStore.ListPendingInvitationsAsync(
            user.Id,
            NotebookInvitationRecipient.Identifiers(user),
            cancellationToken
        );

        return Result.Success<IReadOnlyList<NotebookInvitationResponse>>(
            invitations
                .Select(invitation => new NotebookInvitationResponse(
                    invitation.Id,
                    invitation.NotebookId,
                    invitation.Title,
                    invitation.OwnerUserName,
                    invitation.OwnerDisplayName,
                    NotebookRoleNames.ToName(invitation.Role)
                ))
                .ToList()
        );
    }
}
