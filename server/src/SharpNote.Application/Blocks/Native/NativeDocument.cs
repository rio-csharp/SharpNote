using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Blocks.Shared;
using SharpNote.Application.Common;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Native;

public sealed record ImportPageNativeRequest(string Document, string Mode);

public static class NativeDocument
{
    public const long MaxRequestSizeBytes = 64L * 1024 * 1024;

    private sealed record Document(int SchemaVersion, Node[] Blocks);

    private sealed record Node(string Type, JsonElement Content, Node[] Children);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static readonly JsonWriterOptions WriterOptions = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string DescribeSchema() => """
        Native JSON document shape: {"schemaVersion":1,"blocks":[{"type":"paragraph","content":{"spans":[{"text":"Hello","marks":[{"kind":"bold"},{"kind":"color","name":"warning"},{"kind":"highlight","name":"info"}]}]},"children":[]}]}.
        Omit "marks" on spans with no marks (omitted or null is treated as empty). Omit optional scalar fields and "table.header" when null.
        Block types and content:
        - paragraph, quote, toggle, bulleted-list: {"spans":[...]}
        - heading: {"level":1-6,"spans":[...]}
        - callout: {"variant":"note|tip|important|warning|caution","spans":[...]}
        - numbered-list: {"spans":[...],"start"?:number}
        - todo: {"checked":boolean,"spans":[...]}
        - code: {"code":"...","language":"...","caption"?:"..."} (use "mermaid" to render Mermaid diagrams; use "tree" to render interactive directory trees)
        - divider: {}
        - table: {"alignments":["none|left|center|right"],"header"?:[...],"rows":[[...]]}
        - image: {"url":"...","alt"?:"...","caption"?:"..."}
        - audio: {"url":"...","title"?:"...","subtitleUrl"?:"...","caption"?:"..."}
        - math: {"expression":"..."}
        - footnote: {"identifier":"...","spans":[...]}
        List items (bulleted-list, numbered-list, todo) are single item blocks, not wrapper lists; consecutive sibling items form a list.
        Container blocks (may have non-empty children): quote, callout, toggle, bulleted-list, numbered-list, todo, footnote.
        Inline mark kinds: bold, italic, underline, strike, code, kbd, sup, sub, math, pronunciation, link ({"kind":"link","href":"..."}), audio ({"kind":"audio","href":"..."}), audioButton ({"kind":"audioButton","href":"..."}), color or highlight ({"kind":"color","name":"primary|info|success|warning|danger|muted"}), footnoteRef ({"kind":"footnoteRef","id":"..."}).
        """;

    public static string Export(IReadOnlyList<Block> blocks)
    {
        var children = blocks.Order(Block.OrderComparer).ToLookup(b => b.ParentBlockId);
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, WriterOptions))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", 1);
            writer.WritePropertyName("blocks");
            WriteNodes(writer, null, children);
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }

    private static void WriteNodes(Utf8JsonWriter writer, Guid? parentId, ILookup<Guid?, Block> children)
    {
        writer.WriteStartArray();
        foreach (var block in children[parentId])
        {
            writer.WriteStartObject();
            writer.WriteString("type", block.Type);
            writer.WritePropertyName("content");
            writer.WriteRawValue(block.ContentJson, skipInputValidation: true);
            writer.WritePropertyName("children");
            WriteNodes(writer, block.Id, children);
            writer.WriteEndObject();
        }

        writer.WriteEndArray();
    }

    public static Result<IReadOnlyList<ImportedBlock>> Parse(string document)
    {
        if (string.IsNullOrWhiteSpace(document))
        {
            return BlockErrors.InvalidPayload("Select a SharpNote document.");
        }

        Document? file;
        try
        {
            file = JsonSerializer.Deserialize<Document>(document, Options);
        }
        catch (JsonException)
        {
            return BlockErrors.InvalidPayload("Malformed SharpNote document.");
        }

        if (file is not { SchemaVersion: 1, Blocks: not null })
        {
            return BlockErrors.InvalidPayload("Unsupported SharpNote document format.");
        }

        var count = 0;
        return ConvertNodes(file.Blocks, depth: 1, ref count);
    }

    private static Result<IReadOnlyList<ImportedBlock>> ConvertNodes(Node[] nodes, int depth, ref int count)
    {
        if (nodes.Length > 0 && depth > Block.MaxDepth)
        {
            return BlockErrors.InvalidPayload("Too many nested blocks.");
        }

        count += nodes.Length;
        if (count > Block.MaxBlocksPerPage)
        {
            return BlockErrors.MaxBlocksExceeded;
        }

        var result = new List<ImportedBlock>(nodes.Length);
        foreach (var node in nodes)
        {
            if (
                node?.Children is null
                || string.IsNullOrWhiteSpace(node.Type)
                || (node.Children.Length > 0 && !BlockTypes.CanHaveChildren(node.Type))
            )
            {
                return BlockErrors.InvalidPayload("Invalid SharpNote block structure.");
            }

            if (!BlockPayloadSerializer.TryNormalize(node.Type, node.Content, out var payload, out var error))
            {
                return error!;
            }

            var nested = ConvertNodes(node.Children, depth + 1, ref count);
            if (!nested.IsSuccess)
            {
                return nested.Error;
            }

            result.Add(new(node.Type, payload!.ContentJson, payload.PlainText, nested.Value!));
        }

        return Result.Success<IReadOnlyList<ImportedBlock>>(result);
    }
}
