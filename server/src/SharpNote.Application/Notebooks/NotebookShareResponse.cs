namespace SharpNote.Application.Notebooks;

public sealed record NotebookShareResponse(Guid NotebookId, string RecipientUserName, string RecipientDisplayName, string Role, DateTimeOffset GrantedAtUtc);
