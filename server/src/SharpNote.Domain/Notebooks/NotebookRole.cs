namespace SharpNote.Domain.Notebooks;

/// <summary>
/// Ordered by what each role may do: a role also grants everything the roles below it grant, so the
/// declared order is load-bearing and a new role belongs where its powers place it.
/// </summary>
public enum NotebookRole
{
    Read,
    Write,
    Manage,
}

public static class NotebookRoleExtensions
{
    public static bool Grants(this NotebookRole role, NotebookRole requiredRole) => role >= requiredRole;
}
