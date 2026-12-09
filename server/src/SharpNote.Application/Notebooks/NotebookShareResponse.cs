namespace SharpNote.Application.Notebooks;

public sealed record NotebookShareResponse(Guid NotebookId, string Recipient, string Role, DateTimeOffset GrantedAtUtc, bool IsPending);
