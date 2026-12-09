using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks;

public static class NotebookVisibilityNames
{
    public const string Private = "private";
    public const string Public = "public";

    public static string ToName(NotebookVisibility visibility) =>
        visibility switch
        {
            NotebookVisibility.Private => Private,
            NotebookVisibility.Public => Public,
            _ => throw new ArgumentOutOfRangeException(nameof(visibility), visibility, "Unsupported notebook visibility."),
        };

    public static bool TryParse(string? value, out NotebookVisibility visibility)
    {
        NotebookVisibility? parsed = value?.Trim().ToLowerInvariant() switch
        {
            Public => NotebookVisibility.Public,
            Private => NotebookVisibility.Private,
            _ => null,
        };

        visibility = parsed ?? default;
        return parsed.HasValue;
    }
}
