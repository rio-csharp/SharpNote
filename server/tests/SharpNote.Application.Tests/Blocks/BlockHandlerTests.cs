using System.Text.Json;
using SharpNote.Application.Blocks;
using SharpNote.Application.Blocks.ApplyBlockOps;
using SharpNote.Application.Blocks.ExportPageMarkdown;
using SharpNote.Application.Blocks.ImportPageMarkdown;
using SharpNote.Application.Blocks.ListPageBlocks;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.Shared;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Application.Tests.Notebooks;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Tests.Blocks;

public class BlockHandlerTests
{
    private static JsonElement Json(string raw)
    {
        using var doc = JsonDocument.Parse(raw);
        return doc.RootElement.Clone();
    }

    private static (
        NotebookScenario Scenario,
        FakePageRepository Pages,
        FakeBlockRepository Blocks,
        PageAccessResolver Access,
        Page Document,
        Page Folder
    ) Setup()
    {
        var scenario = new NotebookScenario();
        var pages = new FakePageRepository();
        var blocks = new FakeBlockRepository();
        var previousOnSave = scenario.UnitOfWork.OnSave;
        scenario.UnitOfWork.OnSave = () =>
        {
            previousOnSave?.Invoke();
            pages.Commit();
            blocks.Commit();
        };

        var access = new PageAccessResolver(
            scenario.CurrentUserService,
            scenario.Notebooks,
            scenario.Notebooks,
            scenario.AccessResolver,
            scenario.ReadAccessEvaluator,
            pages,
            pages
        );

        var notebook = scenario.AddNotebook();
        var doc = Page.Create(notebook.Id, null, PageKind.Document, "Doc", "doc", SortKeys.First(), scenario.Clock.GetUtcNow());
        var folder = Page.Create(notebook.Id, null, PageKind.Folder, "Folder", "folder", "z", scenario.Clock.GetUtcNow());
        pages.Seed(doc, folder);

        return (scenario, pages, blocks, access, doc, folder);
    }

    [Fact]
    public async Task ApplyBatch_supports_tempId_chaining_type_change_move_and_cascade_delete()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var batchHandler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var listHandler = new ListPageBlocksQueryHandler(access, blocks);

        var insertResult = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "t-quote",
                        Type: BlockTypes.Quote,
                        Content: Json("""{"spans":[{"text":"Parent","marks":[]}]}""")
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "t-child",
                        Type: BlockTypes.Paragraph,
                        ParentBlockId: "t-quote",
                        Content: Json("""{"spans":[{"text":"Child","marks":[]}]}""")
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "t-second",
                        Type: BlockTypes.Paragraph,
                        AfterBlockId: "t-quote",
                        Content: Json("""{"spans":[{"text":"Second","marks":[]}]}""")
                    ),
                ]
            ),
            default
        );

        Assert.True(insertResult.IsSuccess);
        Assert.Equal(3, insertResult.Value!.Results.Count);
        var quoteId = insertResult.Value.Results[0].BlockId;
        var childId = insertResult.Value.Results[1].BlockId;
        var secondId = insertResult.Value.Results[2].BlockId;

        var invalidTypeChange = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Update,
                        BlockId: quoteId.ToString(),
                        Type: BlockTypes.Paragraph,
                        Content: Json("""{"spans":[{"text":"Cannot shrink","marks":[]}]}"""),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );
        Assert.False(invalidTypeChange.IsSuccess);
        Assert.Equal(BlockErrors.TypeChangeHasChildren.Code, invalidTypeChange.Error!.Code);

        var updateSecond = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Update,
                        BlockId: secondId.ToString(),
                        Type: BlockTypes.Heading,
                        Content: Json("""{"level":2,"spans":[{"text":"Promoted","marks":[]}]}"""),
                        BaseVersion: 1
                    ),
                    new BlockOpRequest(BlockOpNames.Move, BlockId: secondId.ToString(), AfterBlockId: null, BaseVersion: 2),
                ]
            ),
            default
        );
        Assert.True(updateSecond.IsSuccess);
        Assert.Equal(3, updateSecond.Value!.Results[1].Version);

        var staleUpdate = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Update,
                        BlockId: secondId.ToString(),
                        Content: Json("""{"level":2,"spans":[{"text":"Stale","marks":[]}]}"""),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );
        Assert.False(staleUpdate.IsSuccess);
        Assert.Equal(BlockErrors.VersionConflict.Code, staleUpdate.Error!.Code);

        var deleteQuote = await batchHandler.Handle(
            new ApplyBlockOpsCommand(doc.Id, [new BlockOpRequest(BlockOpNames.Delete, BlockId: quoteId.ToString())]),
            default
        );
        Assert.True(deleteQuote.IsSuccess);

        var listed = await listHandler.Handle(new ListPageBlocksQuery(doc.Id), default);
        Assert.True(listed.IsSuccess);
        var remaining = Assert.Single(listed.Value!);
        Assert.Equal(secondId, remaining.Id);
        Assert.Equal(BlockTypes.Heading, remaining.Type);
        Assert.DoesNotContain(listed.Value!, b => b.Id == childId);
    }

    [Fact]
    public async Task Archived_page_allows_reads_and_blocks_writes_and_markdown_import()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        doc.Update(doc.Title, isArchived: true, s.Clock.GetUtcNow());

        var listHandler = new ListPageBlocksQueryHandler(access, blocks);
        var exportHandler = new ExportPageMarkdownQueryHandler(access, blocks);
        var batchHandler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var importHandler = new ImportPageMarkdownCommandHandler(access, blocks, s.UnitOfWork, s.Clock);

        Assert.True((await listHandler.Handle(new ListPageBlocksQuery(doc.Id), default)).IsSuccess);
        Assert.True((await exportHandler.Handle(new ExportPageMarkdownQuery(doc.Id), default)).IsSuccess);

        var batchResult = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [new BlockOpRequest(BlockOpNames.Insert, Type: BlockTypes.Paragraph, Content: Json("""{"spans":[]}"""))]
            ),
            default
        );
        Assert.False(batchResult.IsSuccess);
        Assert.Equal(BlockErrors.PageArchived.Code, batchResult.Error!.Code);

        var importResult = await importHandler.Handle(
            new ImportPageMarkdownCommand(doc.Id, "# Hello", MarkdownImportModes.Replace),
            default
        );
        Assert.False(importResult.IsSuccess);
        Assert.Equal(BlockErrors.PageArchived.Code, importResult.Error!.Code);
    }

    [Fact]
    public async Task Folder_pages_and_trashed_pages_reject_block_operations()
    {
        var (s, _, blocks, access, doc, folder) = Setup();
        var listHandler = new ListPageBlocksQueryHandler(access, blocks);
        var batchHandler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);

        var folderList = await listHandler.Handle(new ListPageBlocksQuery(folder.Id), default);
        Assert.False(folderList.IsSuccess);
        Assert.Equal(BlockErrors.PageCannotHaveContent.Code, folderList.Error!.Code);

        var folderBatch = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                folder.Id,
                [new BlockOpRequest(BlockOpNames.Insert, Type: BlockTypes.Paragraph, Content: Json("""{"spans":[]}"""))]
            ),
            default
        );
        Assert.False(folderBatch.IsSuccess);
        Assert.Equal(BlockErrors.PageCannotHaveContent.Code, folderBatch.Error!.Code);

        doc.MoveToTrash(doc.Id, s.Clock.GetUtcNow());
        var trashedBatch = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [new BlockOpRequest(BlockOpNames.Insert, Type: BlockTypes.Paragraph, Content: Json("""{"spans":[]}"""))]
            ),
            default
        );
        Assert.False(trashedBatch.IsSuccess);
        Assert.Equal(PageErrors.InTrash.Code, trashedBatch.Error!.Code);
    }

    [Fact]
    public async Task ImportMarkdown_supports_replace_and_append_modes()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var importHandler = new ImportPageMarkdownCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var exportHandler = new ExportPageMarkdownQueryHandler(access, blocks);

        var first = await importHandler.Handle(
            new ImportPageMarkdownCommand(doc.Id, "# Intro\n\nParagraph one", MarkdownImportModes.Replace),
            default
        );
        Assert.True(first.IsSuccess);
        Assert.Equal(2, first.Value!.Count);

        var appended = await importHandler.Handle(
            new ImportPageMarkdownCommand(doc.Id, "## Next\n\nParagraph two", MarkdownImportModes.Append),
            default
        );
        Assert.True(appended.IsSuccess);
        Assert.Equal(4, appended.Value!.Count);

        var exported = await exportHandler.Handle(new ExportPageMarkdownQuery(doc.Id), default);
        Assert.True(exported.IsSuccess);
        Assert.Contains("# Intro", exported.Value!.Markdown);
        Assert.Contains("## Next", exported.Value.Markdown);

        var replaced = await importHandler.Handle(
            new ImportPageMarkdownCommand(doc.Id, "Fresh start", MarkdownImportModes.Replace),
            default
        );
        Assert.True(replaced.IsSuccess);
        Assert.Single(replaced.Value!);
    }

    [Fact]
    public async Task ApplyBatch_rejects_guid_tempId_in_validator_and_handler()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var guidTempId = Guid.CreateVersion7().ToString();
        var command = new ApplyBlockOpsCommand(
            doc.Id,
            [new BlockOpRequest(BlockOpNames.Insert, TempId: guidTempId, Type: BlockTypes.Paragraph, Content: Json("""{"spans":[]}"""))]
        );

        var validator = new ApplyBlockOpsCommandValidator();
        var validation = await validator.ValidateAsync(command);
        Assert.False(validation.IsValid);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var result = await handler.Handle(command, default);
        Assert.False(result.IsSuccess);
        Assert.Equal("block_invalid_temp_id", result.Error!.Code);
    }

    [Fact]
    public async Task ApplyBatch_returns_final_sort_keys_and_rekeyed_siblings_after_rebalance()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var now = s.Clock.GetUtcNow();
        var longKeyA = new string('0', BlockSortKeys.RebalanceThreshold) + "1";
        var longKeyB = new string('0', BlockSortKeys.RebalanceThreshold) + "2";
        var blockA = Block.Create(doc.Id, null, BlockTypes.Paragraph, """{"spans":[]}""", "", longKeyA, now);
        var blockB = Block.Create(doc.Id, null, BlockTypes.Paragraph, """{"spans":[]}""", "", longKeyB, now);
        blocks.Blocks.AddRange([blockA, blockB]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var result = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "t-mid",
                        Type: BlockTypes.Paragraph,
                        AfterBlockId: blockA.Id.ToString(),
                        Content: Json("""{"spans":[{"text":"Middle","marks":[]}]}""")
                    ),
                ]
            ),
            default
        );

        Assert.True(result.IsSuccess);
        var inserted = Assert.Single(result.Value!.Results);
        Assert.Equal(2, result.Value.Rekeyed.Count);

        var rekeyedMap = result.Value.Rekeyed.ToDictionary(item => item.BlockId, item => item.SortKey);
        Assert.Equal(blockA.SortKey, rekeyedMap[blockA.Id]);
        Assert.Equal(blockB.SortKey, rekeyedMap[blockB.Id]);
        Assert.True(string.CompareOrdinal(rekeyedMap[blockA.Id], inserted.SortKey) < 0);
        Assert.True(string.CompareOrdinal(inserted.SortKey, rekeyedMap[blockB.Id]) < 0);
    }

    [Fact]
    public async Task ImportMarkdown_rejects_oversized_block_without_replacing_existing_content()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var importHandler = new ImportPageMarkdownCommandHandler(access, blocks, s.UnitOfWork, s.Clock);

        var seed = await importHandler.Handle(new ImportPageMarkdownCommand(doc.Id, "Keep me", MarkdownImportModes.Replace), default);
        Assert.True(seed.IsSuccess);

        var hugeMarkdown = "```txt\n" + new string('x', Block.MaxContentJsonLength + 1024) + "\n```";
        var failed = await importHandler.Handle(new ImportPageMarkdownCommand(doc.Id, hugeMarkdown, MarkdownImportModes.Replace), default);
        Assert.False(failed.IsSuccess);
        Assert.Equal("block_payload_invalid", failed.Error!.Code);

        var remaining = Assert.Single(blocks.Blocks);
        Assert.Equal("Keep me", remaining.PlainText);
    }

    [Fact]
    public async Task ApplyBatch_and_ImportMarkdown_return_common_concurrency_conflict_on_save_failure()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        s.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new Exception("Concurrent update"));

        var batchHandler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var batchResult = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [new BlockOpRequest(BlockOpNames.Insert, Type: BlockTypes.Paragraph, Content: Json("""{"spans":[]}"""))]
            ),
            default
        );
        Assert.False(batchResult.IsSuccess);
        Assert.Equal(CommonErrors.ConcurrencyConflict.Code, batchResult.Error!.Code);

        var importHandler = new ImportPageMarkdownCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var importResult = await importHandler.Handle(new ImportPageMarkdownCommand(doc.Id, "Hello", MarkdownImportModes.Replace), default);
        Assert.False(importResult.IsSuccess);
        Assert.Equal(CommonErrors.ConcurrencyConflict.Code, importResult.Error!.Code);
    }

    [Fact]
    public async Task ApplyBatch_treats_redundant_child_delete_after_parent_delete_as_idempotent()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var now = s.Clock.GetUtcNow();
        var parent = Block.Create(doc.Id, null, BlockTypes.Quote, """{"spans":[]}""", "", SortKeys.First(), now);
        var child = Block.Create(doc.Id, parent.Id, BlockTypes.Paragraph, """{"spans":[]}""", "", SortKeys.First(), now);
        blocks.Blocks.AddRange([parent, child]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var result = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(BlockOpNames.Delete, BlockId: parent.Id.ToString()),
                    new BlockOpRequest(BlockOpNames.Delete, BlockId: child.Id.ToString(), BaseVersion: 1),
                ]
            ),
            default
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Results.Count);
        Assert.Empty(blocks.Blocks);
    }
}
