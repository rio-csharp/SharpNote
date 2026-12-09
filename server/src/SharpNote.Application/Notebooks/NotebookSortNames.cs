namespace SharpNote.Application.Notebooks;

public static class NotebookSortNames
{
    public const string UpdatedDesc = "updated_desc";
    public const string CreatedDesc = "created_desc";
    public const string TitleAsc = "title_asc";

    public static bool TryParse(string? value, out NotebookSort sort)
    {
        NotebookSort? parsed = value?.Trim().ToLowerInvariant() switch
        {
            UpdatedDesc => NotebookSort.UpdatedDesc,
            CreatedDesc => NotebookSort.CreatedDesc,
            TitleAsc => NotebookSort.TitleAsc,
            _ => null,
        };

        sort = parsed ?? default;
        return parsed.HasValue;
    }

    public static bool TryParseOptional(string? value, out NotebookSort? sort)
    {
        if (value is null)
        {
            sort = null;
            return true;
        }

        if (TryParse(value, out var parsed))
        {
            sort = parsed;
            return true;
        }

        sort = null;
        return false;
    }
}
