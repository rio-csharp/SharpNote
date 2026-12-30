using Microsoft.Extensions.AI;

namespace SharpNote.Application.Ai;

public interface IAiToolProvider
{
    string Instructions { get; }
    IReadOnlyList<AIFunction> AllTools { get; }
    bool IsToolAllowed(string toolName, AiPermissionMode mode);
    bool IsToolReadOnly(string toolName) => false;
}
