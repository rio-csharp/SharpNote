using SharpNote.Application.Blocks.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Blocks.ImportPageMarkdown;

public sealed record ImportPageMarkdownRequest(string Markdown, string Mode);

public sealed record ImportPageMarkdownCommand(Guid PageId, string Markdown, string Mode = BlockImportModes.Replace)
    : ICommand<Result<IReadOnlyList<BlockResponse>>>;
