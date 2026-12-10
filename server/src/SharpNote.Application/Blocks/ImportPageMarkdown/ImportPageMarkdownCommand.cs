using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Blocks.ImportPageMarkdown;

public static class MarkdownImportModes
{
    public const string Replace = "replace";
    public const string Append = "append";
}

public sealed record ImportPageMarkdownRequest(string Markdown, string? Mode = null);

public sealed record ImportPageMarkdownCommand(Guid PageId, string Markdown, string Mode = MarkdownImportModes.Replace)
    : ICommand<Result<IReadOnlyList<BlockResponse>>>;
