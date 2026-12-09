namespace SharpNote.Application.Notebooks;

public enum NotebookAccessKind
{
    Public,
    Owner,
    Shared,
    AccessCode,
}

public static class NotebookAccessNames
{
    public const string Public = "public";

    public const string Owner = "owner";

    public const string Shared = "shared";

    public const string AccessCode = "access-code";

    public static string ToName(NotebookAccessKind access) =>
        access switch
        {
            NotebookAccessKind.Public => Public,
            NotebookAccessKind.Owner => Owner,
            NotebookAccessKind.Shared => Shared,
            NotebookAccessKind.AccessCode => AccessCode,
            _ => throw new ArgumentOutOfRangeException(nameof(access), access, "Unsupported notebook access kind."),
        };
}
