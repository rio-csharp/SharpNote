using System.Text.Encodings.Web;
using System.Text.Json;
using SharpNote.Application.Blocks.Markdown;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Blocks.Native;

public sealed record ImportPageNativeRequest(string Document, string Mode);

public sealed record ImportPageNativeCommand(Guid PageId, string Document, string Mode) : ICommand<Result<IReadOnlyList<BlockResponse>>>;

public static class NativeDocument
{
    private sealed record Document(int SchemaVersion, Node[] Blocks);

    private sealed record Node(string Type, JsonElement Content, Node[] Children);

    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Export(IReadOnlyList<BlockResponse> blocks)
    {
        var children = blocks.OrderBy(b => b.SortKey, StringComparer.Ordinal).ThenBy(b => b.Id).ToLookup(b => b.ParentBlockId);
        Node[] Build(Guid? id) => children[id].Select(b => new Node(b.Type, b.Content, Build(b.Id))).ToArray();
        return JsonSerializer.Serialize(new Document(1, Build(null)), Options);
    }

    public static Result<IReadOnlyList<ParsedMarkdownBlock>> Parse(string document)
    {
        if (string.IsNullOrWhiteSpace(document))
            return BlockErrors.InvalidPayload("Select a SharpNote document.");
        var count = 0;
        Result<IReadOnlyList<ParsedMarkdownBlock>> Convert(Node[] nodes, int depth)
        {
            if (nodes.Length > 0 && depth > Block.MaxDepth)
                return BlockErrors.InvalidPayload("Too many nested blocks.");
            count += nodes.Length;
            if (count > Block.MaxBlocksPerPage)
                return BlockErrors.MaxBlocksExceeded;
            var result = new List<ParsedMarkdownBlock>(nodes.Length);
            foreach (var node in nodes)
            {
                if (
                    node?.Children is null
                    || string.IsNullOrWhiteSpace(node.Type)
                    || (node.Children.Length > 0 && !BlockTypes.CanHaveChildren(node.Type))
                )
                    return BlockErrors.InvalidPayload("Invalid SharpNote block structure.");
                if (!BlockPayloadSerializer.TryNormalize(node.Type, node.Content, out var payload, out var error))
                    return error!;
                var nested = Convert(node.Children, depth + 1);
                if (!nested.IsSuccess)
                    return nested.Error;
                result.Add(new(node.Type, payload!.ContentJson, payload.PlainText, nested.Value!));
            }
            return Result.Success<IReadOnlyList<ParsedMarkdownBlock>>(result);
        }
        try
        {
            var file = JsonSerializer.Deserialize<Document>(document, Options);
            if (file is { SchemaVersion: 1, Blocks: not null })
                return Convert(file.Blocks, 1);
        }
        catch (JsonException)
        {
            return BlockErrors.InvalidPayload("Malformed SharpNote document.");
        }
        return BlockErrors.InvalidPayload("Unsupported SharpNote document format.");
    }
}
