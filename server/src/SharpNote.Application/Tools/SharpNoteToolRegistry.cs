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
        Use Markdown tools (export_page_markdown / import_page_markdown) for normal page reading and writing.
        Use native JSON tools (export_page_native / import_page_native) when you need exact structure, text color, highlight marks, audio players, English word pronunciation marks, speakable audio text, inline speaker buttons, or other formats Markdown cannot express; call get_native_document_schema or export_page_native first when you need the native JSON schema. Omit "marks" on spans with no marks and omit null "table.header" or optional scalar fields.
        Use lookup_word_pronunciation (or lookup_word_pronunciations for multiple words, up to 50 unique words per call) to look up the phonetic transcription, definitions, and audio URL of English words in SharpNote's persistent dictionary.
        SharpNote has two distinct inline pronunciation/audio marks via native JSON tools (do not combine them on the same span):
        - `{"kind":"pronunciation"}`: apply ONLY to the English word text itself (e.g. `abandon`); clicking it in read mode opens a dictionary popover with phonetic, English definitions, and audio playback without needing any audio URL. Never apply it to phonetic symbols (e.g. `/əˈbændən/`) or non-English text.
        - `{"kind":"audio","href":"..."}` (or `{"kind":"audioButton","href":"..."}`): apply to any text (such as a phonetic transcription `/əˈbændən/` or sentence) to play audio directly on click without opening a dictionary popover—for example using the `/api/pronunciations/<word>/audio` URL returned by lookup_word_pronunciation.
        Use search_notes or get_notebook_page_tree to discover pages, and list_page_blocks / apply_block_ops for fine-grained block edits.
        To upload images, audio files, or subtitles, call create_media_upload_ticket with the required notebookId to obtain a reusable 15-minute uploadUrl and ticket, POST each file as multipart/form-data (field 'file') with header `X-Upload-Ticket: <ticket>`, and reference the returned `/api/media/<id>` URL in Markdown or native JSON blocks. Upload tickets reject `.md` files (use import_page_markdown for Markdown). Use get_media_quota and delete_media to inspect quota or delete media assets.

        SharpNote Markdown dialect:
        - Standard Markdown: headings, bold **x**, italic *x*, strike ~~x~~, links [text](url), images, pipe tables, blockquotes, bulleted/numbered/task lists, and fenced code blocks.
        - Subscript ~x~, superscript ^x^, inline math $x$, block math $$...$$ or ```math.
        - Mermaid diagrams: ```mermaid fenced code blocks (stored as standard `code` blocks with `language: "mermaid"`, rendered as diagrams in the page editor and AI chat, and supporting optional `title="Caption"`).
        - Directory trees: ```tree fenced code blocks (stored as standard `code` blocks with `language: "tree"`, rendered as interactive collapsible file trees in read mode and AI chat, supporting trailing `#` or `//` inline comments and optional `title="Caption"`). Use ```tree whenever showing project or folder structures.
        - Callouts: > [!NOTE], [!TIP], [!IMPORTANT], [!WARNING], or [!CAUTION] followed by quoted content.
        - Toggles: <details><summary>Title</summary>...</details>.
        - Footnotes: reference [^id] and definition [^id]: text.
        - Inline HTML marks: <u>, <kbd>, <sup>, <sub>.
        - Code fence captions: ```lang title="Caption".
        - Markdown does not preserve text color, highlight color, audio block subtitles, English word pronunciation marks (`pronunciation`), speakable audio marks (`audio`), or inline speaker buttons (`audioButton`); use native JSON tools when creating or preserving these formats.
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
