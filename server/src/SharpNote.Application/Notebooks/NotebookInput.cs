using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Notebooks;

public static class NotebookInput
{
    public const int MaxSearchLength = 100;

    public const int MaxAccessCodeLength = 4 * NotebookAccessCodeFormat.Length;

    public static string NormalizeTitle(string? value) => value?.Trim() ?? string.Empty;

    public static string? NormalizeDescription(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    public static string? NormalizeIcon(string? value) => EmojiIcon.Normalize(value);

    public static string NormalizeSlug(string? value) => NotebookSlug.Normalize(value);

    public static string? NormalizeSearch(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
