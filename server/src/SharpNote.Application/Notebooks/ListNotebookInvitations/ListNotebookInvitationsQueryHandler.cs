using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;

namespace SharpNote.Application.Notebooks.ListNotebookInvitations;

public sealed class ListNotebookInvitationsQueryHandler(
    ICurrentUserAccessor currentUser,
    IUserRepository users,
    INotebookShareRepository shares
) : IQueryHandler<ListNotebookInvitationsQuery, Result<IReadOnlyList<NotebookInvitationResponse>>>
{
    public async Task<Result<IReadOnlyList<NotebookInvitationResponse>>> Handle(
        ListNotebookInvitationsQuery query,
        CancellationToken cancellationToken
    )
    {
        var recipient = await CurrentUserResolver.RequireAsync(currentUser, users, cancellationToken);
        if (!recipient.IsSuccess)
        {
            return Result.Failure<IReadOnlyList<NotebookInvitationResponse>>(recipient.Error!);
        }

        var user = recipient.Value!;
        var invitations = await shares.ListPendingInvitationsAsync(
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
