using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages;

public static class PageKindNames
{
    public const string Document = "document";
    public const string Folder = "folder";

    public static string ToName(PageKind kind) =>
        kind switch
        {
            PageKind.Document => Document,
            PageKind.Folder => Folder,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported page kind."),
        };

    public static bool TryParse(string? value, out PageKind kind)
    {
        PageKind? parsed = value?.Trim().ToLowerInvariant() switch
        {
            Document => PageKind.Document,
            Folder => PageKind.Folder,
            _ => null,
        };

        kind = parsed ?? default;
        return parsed.HasValue;
    }
}
