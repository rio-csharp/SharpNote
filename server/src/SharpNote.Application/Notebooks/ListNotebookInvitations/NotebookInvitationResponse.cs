namespace SharpNote.Application.Notebooks.ListNotebookInvitations;

public sealed record NotebookInvitationResponse(
    Guid Id,
    Guid NotebookId,
    string Title,
    string OwnerUserName,
    string OwnerDisplayName,
    string Role
);
