using System.ComponentModel;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application.Ai;

namespace SharpNote.Application.Tools;

public sealed record SharpNoteToolDescriptor(
    MethodInfo Method,
    string Name,
    string Description,
    bool ReadOnly,
    bool Idempotent,
    bool Destructive,
    AiPermissionMode RequiredMode
);

public sealed class SharpNoteToolRegistry : IAiToolProvider
{
    public const string ToolInstructions = """
        SharpNote personal knowledge base.
        - Reading/writing pages: prefer Markdown tools (`export_page_markdown` / `import_page_markdown`). Use native JSON (`export_page_native` / `import_page_native`, schema via `get_native_document_schema`) when you need formats Markdown cannot preserve: text/highlight colors, audio blocks with subtitles, or inline pronunciation/audio marks. Use `mode='append'` when adding content to the end of a page.
        - Pronunciation & audio marks (native JSON only; do not combine on the same span):
          - `{"kind":"pronunciation"}`: apply only to the English word itself (opens dictionary + audio popover; no audio URL needed).
          - `{"kind":"audio","href":"..."}` / `{"kind":"audioButton","href":"..."}`: apply to phonetic text or sentences to play audio directly on click (e.g. `/api/pronunciations/<word>/audio` from `lookup_word_pronunciation` / `lookup_word_pronunciations`).
        - Media uploads: call `create_media_upload_ticket` (requires `notebookId`), POST multipart/form-data to the returned URL, and reference `/api/media/<id>`.
        - Markdown extensions: `~sub~`, `^sup^`, `$math$` / `$$math$$` / ```math, ```mermaid (diagrams), ```tree (collapsible directory trees with `#`/`//` comments), ```lang title="Caption", callouts (`> [!NOTE]`, `[!TIP]`, `[!IMPORTANT]`, `[!WARNING]`, `[!CAUTION]`), `<details><summary>...</summary>...</details>`, footnotes `[^id]`, and inline `<u>`, `<kbd>`, `<sup>`, `<sub>`.
        """;

    public static readonly JsonSerializerOptions ToolSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static IReadOnlyList<SharpNoteToolDescriptor> Descriptors { get; } = DiscoverTools();

    private static readonly IReadOnlyDictionary<string, AiPermissionMode> RequiredModes = Descriptors.ToDictionary(
        d => d.Name,
        d => d.RequiredMode,
        StringComparer.Ordinal
    );

    private static readonly IReadOnlySet<string> ReadOnlyTools = Descriptors
        .Where(d => d.ReadOnly)
        .Select(d => d.Name)
        .ToHashSet(StringComparer.Ordinal);

    public SharpNoteToolRegistry(IServiceProvider scopedServices)
    {
        AllTools = Descriptors
            .Select(descriptor =>
                AIFunctionFactory.Create(
                    descriptor.Method,
                    arguments => ActivatorUtilities.CreateInstance(arguments.Services ?? scopedServices, descriptor.Method.DeclaringType!),
                    new AIFunctionFactoryOptions
                    {
                        Name = descriptor.Name,
                        Description = $"[Permission: {AiPermissionModes.ToName(descriptor.RequiredMode)}] {descriptor.Description}",
                        SerializerOptions = ToolSerializerOptions,
                    }
                )
            )
            .ToArray();
    }

    public string Instructions => ToolInstructions;

    public IReadOnlyList<AIFunction> AllTools { get; }

    public bool IsToolAllowed(string toolName, AiPermissionMode mode) =>
        RequiredModes.TryGetValue(toolName, out var required) && required <= mode;

    public bool IsToolReadOnly(string toolName) => ReadOnlyTools.Contains(toolName);

    private static SharpNoteToolDescriptor[] DiscoverTools() =>
        typeof(SharpNoteToolRegistry)
            .Assembly.GetTypes()
            .Where(type =>
                type is { IsClass: true, IsAbstract: false } && type.GetCustomAttribute<SharpNoteToolTypeAttribute>() is not null
            )
            .SelectMany(type => type.GetMethods(BindingFlags.Public | BindingFlags.Instance))
            .Select(method => new { Method = method, Attribute = method.GetCustomAttribute<SharpNoteToolAttribute>() })
            .Where(item => item.Attribute is not null)
            .Select(item => new SharpNoteToolDescriptor(
                item.Method,
                item.Attribute!.Name ?? item.Method.Name,
                item.Method.GetCustomAttribute<DescriptionAttribute>()?.Description ?? item.Method.Name,
                item.Attribute.ReadOnly,
                item.Attribute.Idempotent,
                item.Attribute.Destructive,
                ResolveRequiredMode(item.Attribute)
            ))
            .OrderBy(descriptor => descriptor.Name, StringComparer.Ordinal)
            .ToArray();

    private static AiPermissionMode ResolveRequiredMode(SharpNoteToolAttribute attribute)
    {
        if (Enum.IsDefined(attribute.RequiredMode))
            return attribute.RequiredMode;

        return attribute.ReadOnly ? AiPermissionMode.Read : AiPermissionMode.Manage;
    }
}
