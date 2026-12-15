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
    public const string ToolInstructions =
        "SharpNote personal knowledge base. Prefer Markdown tools (export_page_markdown / import_page_markdown) for reading and writing page content, and use search_notes or get_notebook_page_tree to discover pages.";

    public static readonly JsonSerializerOptions ToolSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
    };

    public static IReadOnlyList<SharpNoteToolDescriptor> Descriptors { get; } = DiscoverTools();

    private readonly IReadOnlyList<AIFunction> _readTools;
    private readonly IReadOnlyList<AIFunction> _writeTools;
    private readonly IReadOnlyList<AIFunction> _manageTools;

    public SharpNoteToolRegistry(IServiceProvider rootServices)
    {
        var entries = Descriptors
            .Select(descriptor => new
            {
                descriptor.RequiredMode,
                Function = AIFunctionFactory.Create(
                    descriptor.Method,
                    arguments => ActivatorUtilities.CreateInstance(arguments.Services ?? rootServices, descriptor.Method.DeclaringType!),
                    new AIFunctionFactoryOptions
                    {
                        Name = descriptor.Name,
                        Description = descriptor.Description,
                        SerializerOptions = ToolSerializerOptions,
                    }
                ),
            })
            .ToArray();

        _readTools = entries.Where(e => e.RequiredMode <= AiPermissionMode.Read).Select(e => e.Function).ToArray();
        _writeTools = entries.Where(e => e.RequiredMode <= AiPermissionMode.Write).Select(e => e.Function).ToArray();
        _manageTools = entries.Select(e => e.Function).ToArray();
    }

    public string Instructions => ToolInstructions;

    public IReadOnlyList<AIFunction> GetTools(AiPermissionMode mode) =>
        mode switch
        {
            AiPermissionMode.Read => _readTools,
            AiPermissionMode.Write => _writeTools,
            AiPermissionMode.Manage => _manageTools,
            _ => _readTools,
        };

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
