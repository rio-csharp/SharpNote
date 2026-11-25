namespace SharpNote.Application.Notebooks;

public static class NotebookSortNames
{
    public const string UpdatedDesc = "updated_desc";
    public const string CreatedDesc = "created_desc";
    public const string TitleAsc = "title_asc";

    public static bool TryParse(string? value, out NotebookSort sort)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case UpdatedDesc:
                sort = NotebookSort.UpdatedDesc;
                return true;
            case CreatedDesc:
                sort = NotebookSort.CreatedDesc;
                return true;
            case TitleAsc:
                sort = NotebookSort.TitleAsc;
                return true;
            default:
                sort = NotebookSort.UpdatedDesc;
                return false;
        }
    }
}
