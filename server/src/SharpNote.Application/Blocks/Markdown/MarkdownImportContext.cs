using System.Text;
using Markdig;
using Markdig.Syntax;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Blocks.Shared;
using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Blocks.Markdown;

internal sealed class MarkdownImportContext(MarkdownPipeline pipeline)
{
    public MarkdownPipeline Pipeline { get; } = pipeline;

    public Error? ValidationError { get; private set; }

    public bool HasError => ValidationError is not null;

    public void SetError(Error error) => ValidationError ??= error;

    public static ImportedBlock Make(string type, BlockPayload payload)
    {
        var normalized = BlockPayloadSerializer.Serialize(type, payload);
        return new ImportedBlock(type, normalized.ContentJson, normalized.PlainText, []);
    }

    public static string ExtractLines(LeafBlock leaf)
    {
        var lines = leaf.Lines;
        if (lines.Count == 0)
        {
            return string.Empty;
        }

        var builder = new StringBuilder();
        for (var i = 0; i < lines.Count; i++)
        {
            if (i > 0)
            {
                builder.Append('\n');
            }

            builder.Append(lines.Lines[i].Slice.ToString());
        }

        return builder.ToString();
    }
}
