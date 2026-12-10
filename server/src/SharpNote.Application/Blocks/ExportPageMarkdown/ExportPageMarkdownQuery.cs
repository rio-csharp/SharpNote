using SharpNote.Application.Common;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Blocks.ExportPageMarkdown;

public sealed record ExportPageMarkdownResponse(string Slug, string Markdown);

public sealed record ExportPageMarkdownQuery(Guid PageId, string? Code = null) : IQuery<Result<ExportPageMarkdownResponse>>;
