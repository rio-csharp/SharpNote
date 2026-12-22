namespace SharpNote.Application.Notebooks;

public sealed record NotebookShareResponse(Guid NotebookId, string Recipient, DateTimeOffset GrantedAtUtc);
