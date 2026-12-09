using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages;

public static class PageKindNames
{
    public const string Document = "document";
    public const string Folder = "folder";

    public static string ToName(PageKind kind) => kind == PageKind.Folder ? Folder : Document;

    public static bool TryParse(string? value, out PageKind kind)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Document:
                kind = PageKind.Document;
                return true;
            case Folder:
                kind = PageKind.Folder;
                return true;
            default:
                kind = PageKind.Document;
                return false;
        }
    }
}
