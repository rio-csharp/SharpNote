namespace SharpNote.Application.Notebooks;

public sealed record NotebookAccessCodeStatusResponse(bool IsEnabled, DateTimeOffset? CreatedAtUtc, DateTimeOffset? UpdatedAtUtc);
