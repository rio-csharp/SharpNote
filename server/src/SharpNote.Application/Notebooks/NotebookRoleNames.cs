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
            NotebookRole.Read => Read,
            NotebookRole.Write => Write,
            NotebookRole.Manage => Manage,
            _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unsupported notebook role."),
        };

    public static bool TryParse(string? value, out NotebookRole role)
    {
        NotebookRole? parsed = value?.Trim().ToLowerInvariant() switch
        {
            Read => NotebookRole.Read,
            Write => NotebookRole.Write,
            Manage => NotebookRole.Manage,
            _ => null,
        };

        role = parsed ?? default;
        return parsed.HasValue;
    }
}
