using SharpNote.Domain.Identity;

namespace SharpNote.Application.Notebooks.Shared;

internal static class NotebookInvitationRecipient
{
    public static IReadOnlyCollection<string> Identifiers(User user)
    {
        // TODO: Once email verification is implemented, only list and accept email invitations for a verified email address.
        return [user.UserName, user.Email];
    }
}
