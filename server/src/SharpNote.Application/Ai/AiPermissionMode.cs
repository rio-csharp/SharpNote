namespace SharpNote.Application.Ai;

public enum AiPermissionMode
{
    Read = 0,
    Write = 1,
    Manage = 2,
}

public static class AiPermissionModes
{
    public const string Read = "read";
    public const string Write = "write";
    public const string Manage = "manage";

    public static string ToName(AiPermissionMode mode) =>
        mode switch
        {
            AiPermissionMode.Write => Write,
            AiPermissionMode.Manage => Manage,
            _ => Read,
        };

    public static bool TryParse(string? value, out AiPermissionMode mode)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            mode = AiPermissionMode.Read;
            return true;
        }

        var trimmed = value.Trim();
        if (trimmed.Equals(Read, StringComparison.OrdinalIgnoreCase))
        {
            mode = AiPermissionMode.Read;
            return true;
        }
        if (trimmed.Equals(Write, StringComparison.OrdinalIgnoreCase))
        {
            mode = AiPermissionMode.Write;
            return true;
        }
        if (trimmed.Equals(Manage, StringComparison.OrdinalIgnoreCase))
        {
            mode = AiPermissionMode.Manage;
            return true;
        }

        mode = AiPermissionMode.Read;
        return false;
    }
}
