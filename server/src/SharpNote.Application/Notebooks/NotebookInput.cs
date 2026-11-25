using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks;

public static class NotebookInput
{
    public static string NormalizeTitle(string? value) => value?.Trim() ?? string.Empty;

    public static string? NormalizeDescription(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static string NormalizeSlug(string? value) => NotebookSlug.Normalize(value);
}
