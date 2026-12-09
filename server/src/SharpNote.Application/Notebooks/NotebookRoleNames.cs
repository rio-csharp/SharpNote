using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks;

public static class NotebookRoleNames
{
    public const string Read = "read";
    public const string Write = "write";
    public const string Manage = "manage";

    public static string ToName(NotebookRole role) =>
        role switch
        {
            NotebookRole.Write => Write,
            NotebookRole.Manage => Manage,
            _ => Read,
        };

    public static bool TryParse(string? value, out NotebookRole role)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case Read:
                role = NotebookRole.Read;
                return true;
            case Write:
                role = NotebookRole.Write;
                return true;
            case Manage:
                role = NotebookRole.Manage;
                return true;
            default:
                role = NotebookRole.Read;
                return false;
        }
    }
}
