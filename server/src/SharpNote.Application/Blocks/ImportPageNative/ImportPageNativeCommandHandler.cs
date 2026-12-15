using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Blocks.Native;
using SharpNote.Application.Blocks.Shared;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages.Abstractions;

namespace SharpNote.Application.Blocks.ImportPageNative;

public sealed class ImportPageNativeCommandHandler(
    IPageAccessResolver accessResolver,
    IBlockRepository blockRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
) : ICommandHandler<ImportPageNativeCommand, Result<IReadOnlyList<BlockResponse>>>
{
    public Task<Result<IReadOnlyList<BlockResponse>>> Handle(ImportPageNativeCommand command, CancellationToken cancellationToken) =>
        PageBlockImporter.ImportAsync(
            accessResolver,
            blockRepository,
            unitOfWork,
            timeProvider,
            command.PageId,
            command.Mode,
            () => NativeDocument.Parse(command.Document),
            cancellationToken
        );
}
