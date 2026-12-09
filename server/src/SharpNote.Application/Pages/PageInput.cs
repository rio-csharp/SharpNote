using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages;

public static class PageInput
{
    public static string NormalizeTitle(string? value) => value?.Trim() ?? string.Empty;

    public static string NormalizeSlug(string? value) => PageSlug.Normalize(value);
}
