namespace SharpNote.Application.Blocks.Markdown;

public sealed record ParsedMarkdownBlock(string Type, string ContentJson, string PlainText, IReadOnlyList<ParsedMarkdownBlock> Children);
