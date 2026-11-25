using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks;

public static class NotebookVisibilityNames
{
    public const string Private = "private";
    public const string Public = "public";

    public static string ToName(NotebookVisibility visibility)
        => visibility == NotebookVisibility.Public ? Public : Private;

    public static bool TryParse(string? value, out NotebookVisibility visibility)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Public:
                visibility = NotebookVisibility.Public;
                return true;
            case Private:
                visibility = NotebookVisibility.Private;
                return true;
            default:
                visibility = NotebookVisibility.Private;
                return false;
        }
    }
}
