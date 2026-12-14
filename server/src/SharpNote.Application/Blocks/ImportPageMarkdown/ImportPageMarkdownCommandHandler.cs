using SharpNote.Application.Blocks.Abstractions;
using SharpNote.Application.Blocks.Markdown;
using SharpNote.Application.Blocks.Native;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.Abstractions;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Blocks.ImportPageMarkdown;

public sealed class ImportPageMarkdownCommandHandler(
    IPageAccessResolver accessResolver,
    IBlockRepository blockRepository,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider
)
    : ICommandHandler<ImportPageMarkdownCommand, Result<IReadOnlyList<BlockResponse>>>,
        ICommandHandler<ImportPageNativeCommand, Result<IReadOnlyList<BlockResponse>>>
{
    public Task<Result<IReadOnlyList<BlockResponse>>> Handle(ImportPageMarkdownCommand command, CancellationToken cancellationToken) =>
        ImportAsync(command.PageId, command.Mode, () => MarkdownBlockImporter.Parse(command.Markdown), cancellationToken);

    public Task<Result<IReadOnlyList<BlockResponse>>> Handle(ImportPageNativeCommand command, CancellationToken cancellationToken) =>
        ImportAsync(command.PageId, command.Mode, () => NativeDocument.Parse(command.Document), cancellationToken);

    private async Task<Result<IReadOnlyList<BlockResponse>>> ImportAsync(
        Guid pageId,
        string mode,
        Func<Result<IReadOnlyList<ParsedMarkdownBlock>>> parse,
        CancellationToken cancellationToken
    )
    {
        if (mode is not (MarkdownImportModes.Append or MarkdownImportModes.Replace))
            return BlockErrors.InvalidPayload("Invalid import mode.");
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var grant = await accessResolver.RequireWritePageAsync(pageId, cancellationToken, lockForUpdate: true);
        if (!grant.IsSuccess)
        {
            return grant.Error;
        }

        var page = grant.Value!.Page;
        if (page.IsTrashed)
        {
            return PageErrors.InTrash;
        }

        if (!page.CanHaveContent)
        {
            return BlockErrors.PageCannotHaveContent;
        }

        if (page.IsArchived)
        {
            return BlockErrors.PageArchived;
        }

        var parsedResult = parse();
        if (!parsedResult.IsSuccess)
        {
            return parsedResult.Error;
        }

        var parsed = parsedResult.Value!;
        var parsedCount = CountNodes(parsed);

        var existing = await blockRepository.ListByPageAsync(page.Id, cancellationToken);
        var isReplace = mode == MarkdownImportModes.Replace;

        var totalCount = isReplace ? parsedCount : existing.Count + parsedCount;
        if (totalCount > Block.MaxBlocksPerPage)
        {
            return BlockErrors.MaxBlocksExceeded;
        }

        var now = timeProvider.GetUtcNow();
        var resultingBlocks = new List<Block>(totalCount);

        if (isReplace)
        {
            if (existing.Count > 0)
            {
                blockRepository.RemoveRange(existing);
            }

            var created = MaterializeRoots(page.Id, parsed, existingRoots: [], now);
            blockRepository.AddRange(created);
            resultingBlocks.AddRange(created);
        }
        else
        {
            var existingRoots = existing
                .Where(block => block.ParentBlockId is null)
                .OrderBy(block => block.SortKey, StringComparer.Ordinal)
                .ThenBy(block => block.Id)
                .ToList();

            var created = MaterializeRoots(page.Id, parsed, existingRoots, now);
            blockRepository.AddRange(created);
            resultingBlocks.AddRange(existing);
            resultingBlocks.AddRange(created);
        }

        page.Touch(now);

        var saveResult = await unitOfWork.TrySaveAsync(cancellationToken);
        if (!saveResult.IsSuccess)
        {
            return saveResult.Error;
        }

        await transaction.CommitAsync(cancellationToken);

        var ordered = resultingBlocks
            .OrderBy(block => block.SortKey, StringComparer.Ordinal)
            .ThenBy(block => block.Id)
            .Select(BlockResponse.From)
            .ToList();

        return Result.Success<IReadOnlyList<BlockResponse>>(ordered);
    }

    private static List<Block> MaterializeRoots(
        Guid pageId,
        IReadOnlyList<ParsedMarkdownBlock> parsedRoots,
        List<Block> existingRoots,
        DateTimeOffset now
    )
    {
        var created = new List<Block>();
        if (parsedRoots.Count == 0)
        {
            return created;
        }

        IReadOnlyList<string> rootKeys;
        if (existingRoots.Count == 0)
        {
            rootKeys = SortKeys.EvenlySpaced(parsedRoots.Count);
        }
        else
        {
            var workingSiblings = new List<Block>(existingRoots);
            for (var i = 0; i < parsedRoots.Count; i++)
            {
                var key = SortKeys.KeyForInsert(workingSiblings, workingSiblings.Count);
                var placeholder = Block.Create(
                    pageId,
                    null,
                    parsedRoots[i].Type,
                    parsedRoots[i].ContentJson,
                    parsedRoots[i].PlainText,
                    key,
                    now
                );
                workingSiblings.Add(placeholder);
                created.Add(placeholder);
                MaterializeChildren(pageId, placeholder.Id, parsedRoots[i].Children, now, created);
            }

            return created;
        }

        for (var i = 0; i < parsedRoots.Count; i++)
        {
            var node = parsedRoots[i];
            var block = Block.Create(pageId, null, node.Type, node.ContentJson, node.PlainText, rootKeys[i], now);
            created.Add(block);
            MaterializeChildren(pageId, block.Id, node.Children, now, created);
        }

        return created;
    }

    private static void MaterializeChildren(
        Guid pageId,
        Guid parentId,
        IReadOnlyList<ParsedMarkdownBlock> children,
        DateTimeOffset now,
        List<Block> output
    )
    {
        if (children.Count == 0)
        {
            return;
        }

        var keys = SortKeys.EvenlySpaced(children.Count);
        for (var i = 0; i < children.Count; i++)
        {
            var child = children[i];
            var block = Block.Create(pageId, parentId, child.Type, child.ContentJson, child.PlainText, keys[i], now);
            output.Add(block);
            MaterializeChildren(pageId, block.Id, child.Children, now, output);
        }
    }

    private static int CountNodes(IReadOnlyList<ParsedMarkdownBlock> nodes)
    {
        var total = 0;
        foreach (var node in nodes)
        {
            total += 1 + CountNodes(node.Children);
        }

        return total;
    }
}
