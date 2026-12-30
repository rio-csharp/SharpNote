using SharpNote.Application.Ai;

namespace SharpNote.Application.Tools;

[AttributeUsage(AttributeTargets.Class)]
public sealed class SharpNoteToolTypeAttribute : Attribute;

[AttributeUsage(AttributeTargets.Method)]
public sealed class SharpNoteToolAttribute : Attribute
{
    public string? Name { get; set; }

    // Consecutive ReadOnly tools may execute concurrently in separate DI scopes and must be concurrency-safe.
    public bool ReadOnly { get; set; }
    public bool Idempotent { get; set; }
    public bool Destructive { get; set; }
    public AiPermissionMode RequiredMode { get; set; } = (AiPermissionMode)(-1);
}
