using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Blocks.Markdown;
using SharpNote.Application.Blocks.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Blocks.ImportPageMarkdown;

public sealed class ImportPageMarkdownCommandHandler(
    IPageAccessResolver accessResolver,
    IBlockRepository blockRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ImportPageMarkdownCommand, Result<IReadOnlyList<BlockResponse>>>
{
    public Task<Result<IReadOnlyList<BlockResponse>>> Handle(ImportPageMarkdownCommand command, CancellationToken cancellationToken) =>
        PageBlockImporter.ImportAsync(
            accessResolver,
            blockRepository,
            unitOfWork,
            timeProvider,
            command.PageId,
            command.Mode,
            () => MarkdownBlockImporter.Parse(command.Markdown),
            cancellationToken
        );
}
