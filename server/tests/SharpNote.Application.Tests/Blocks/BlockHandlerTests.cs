using System.Text.Json;
using SharpNote.Application.Blocks;
using SharpNote.Application.Blocks.ApplyBlockOps;
using SharpNote.Application.Blocks.ExportPageMarkdown;
using SharpNote.Application.Blocks.ExportPageNative;
using SharpNote.Application.Blocks.ImportPageMarkdown;
using SharpNote.Application.Blocks.ListPageBlocks;
using SharpNote.Application.Blocks.Shared;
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
        Page Page,
        Page Other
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
            scenario.AccessResolver,
            scenario.ReadAccessEvaluator,
            pages,
            pages
        );

        var notebook = scenario.AddNotebook();
        var page = Page.Create(notebook.Id, null, "Doc", null, "doc", SortKeys.First(), scenario.Clock.GetUtcNow());
        var other = Page.Create(notebook.Id, null, "Other", null, "other", "z", scenario.Clock.GetUtcNow());
        pages.Seed(page, other);

        return (scenario, pages, blocks, access, page, other);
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
                        Content: Json("""{"spans":[{"text":"Parent"}]}""")
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "t-child",
                        Type: BlockTypes.Paragraph,
                        ParentBlockId: "t-quote",
                        Content: Json("""{"spans":[{"text":"Child"}]}""")
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "t-second",
                        Type: BlockTypes.Paragraph,
                        AfterBlockId: "t-quote",
                        Content: Json("""{"spans":[{"text":"Second"}]}""")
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
                        Content: Json("""{"spans":[{"text":"Cannot shrink"}]}"""),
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
                        Content: Json("""{"level":2,"spans":[{"text":"Promoted"}]}"""),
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
                        Content: Json("""{"level":2,"spans":[{"text":"Stale"}]}"""),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );
        Assert.False(staleUpdate.IsSuccess);
        Assert.Equal(BlockErrors.VersionConflict.Code, staleUpdate.Error!.Code);

        var deleteQuote = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Delete,
                        BlockId: quoteId.ToString(),
                        BaseVersion: 1,
                        ExpectedDescendants: [new BlockVersionExpectation(childId, 1)]
                    ),
                ]
            ),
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
    public async Task ApplyBatch_enforces_unified_placement_explicit_parent_and_noop_semantics()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var batchHandler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var listHandler = new ListPageBlocksQueryHandler(access, blocks);
        var initialPageUpdated = doc.UpdatedAtUtc;
        s.Clock.Advance(TimeSpan.FromMinutes(1));

        var seeded = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "t1",
                        Type: BlockTypes.Quote,
                        ParentBlockId: null,
                        AfterBlockId: null,
                        Content: Json("""{"spans":[{"text":"First"}]}""")
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "t0",
                        Type: BlockTypes.Paragraph,
                        ParentBlockId: null,
                        AfterBlockId: null,
                        Content: Json("""{"spans":[{"text":"Prepended"}]}""")
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        TempId: "tc",
                        Type: BlockTypes.Paragraph,
                        ParentBlockId: "t1",
                        AfterBlockId: null,
                        Content: Json("""{"spans":[{"text":"Child"}]}""")
                    ),
                ]
            ),
            default
        );
        Assert.True(seeded.IsSuccess);
        var firstId = seeded.Value!.Results[0].BlockId;
        var prependedId = seeded.Value.Results[1].BlockId;
        var childId = seeded.Value.Results[2].BlockId;

        var list = (await listHandler.Handle(new ListPageBlocksQuery(doc.Id), default)).Value!;
        Assert.Equal([prependedId, firstId], list.Where(b => b.ParentBlockId is null).Select(b => b.Id).ToArray());
        Assert.Equal([childId], list.Where(b => b.ParentBlockId == firstId).Select(b => b.Id).ToArray());

        var mismatch = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        Type: BlockTypes.Paragraph,
                        ParentBlockId: null,
                        AfterBlockId: childId.ToString(),
                        Content: Json("""{"spans":[]}""")
                    ),
                ]
            ),
            default
        );
        Assert.False(mismatch.IsSuccess);
        Assert.Equal(BlockErrors.AfterBlockNotFound.Code, mismatch.Error!.Code);

        s.Clock.Advance(TimeSpan.FromMinutes(5));
        var afterSeed = doc.UpdatedAtUtc;
        Assert.True(afterSeed > initialPageUpdated);

        var noop = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Update,
                        BlockId: prependedId.ToString(),
                        Content: Json("""{"spans":[{"text":"Prepended"}]}"""),
                        BaseVersion: 1
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Move,
                        BlockId: prependedId.ToString(),
                        ParentBlockId: null,
                        AfterBlockId: null,
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );
        Assert.True(noop.IsSuccess);
        Assert.All(noop.Value!.Results, r => Assert.Equal(1, r.Version));
        Assert.Equal(afterSeed, noop.Value.PageUpdatedAtUtc);
        Assert.Equal(afterSeed, doc.UpdatedAtUtc);
    }

    [Fact]
    public async Task Validator_rejects_empty_afterBlockId_and_missing_baseVersion_on_move_and_delete()
    {
        var pageId = Guid.CreateVersion7();
        var blockId = Guid.CreateVersion7().ToString();
        var validator = new ApplyBlockOpsCommandValidator();

        var emptyAfterInsert = new ApplyBlockOpsCommand(
            pageId,
            [new BlockOpRequest(BlockOpNames.Insert, Type: BlockTypes.Paragraph, AfterBlockId: "", Content: Json("""{"spans":[]}"""))]
        );
        Assert.False((await validator.ValidateAsync(emptyAfterInsert)).IsValid);

        var missingBaseVersionMove = new ApplyBlockOpsCommand(pageId, [new BlockOpRequest(BlockOpNames.Move, BlockId: blockId)]);
        Assert.False((await validator.ValidateAsync(missingBaseVersionMove)).IsValid);

        var missingBaseVersionDelete = new ApplyBlockOpsCommand(pageId, [new BlockOpRequest(BlockOpNames.Delete, BlockId: blockId)]);
        Assert.False((await validator.ValidateAsync(missingBaseVersionDelete)).IsValid);
    }

    [Fact]
    public async Task Parent_pages_support_content_while_trashed_pages_reject_block_operations()
    {
        var (s, _, blocks, access, doc, other) = Setup();
        other.MoveTo(doc.Id, SortKeys.First());
        var listHandler = new ListPageBlocksQueryHandler(access, blocks);
        var batchHandler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);

        Assert.True((await listHandler.Handle(new ListPageBlocksQuery(doc.Id), default)).IsSuccess);

        var parentInsert = await batchHandler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [new BlockOpRequest(BlockOpNames.Insert, Type: BlockTypes.Paragraph, Content: Json("""{"spans":[]}"""))]
            ),
            default
        );
        Assert.True(parentInsert.IsSuccess);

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
    public async Task ImportMarkdown_supports_replace_and_append_modes_and_leaves_empty_replace_timestamp_unchanged()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var importHandler = new ImportPageMarkdownCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var exportHandler = new ExportPageMarkdownQueryHandler(access, blocks);
        var nativeExportHandler = new ExportPageNativeQueryHandler(access, blocks);

        var originalUpdated = doc.UpdatedAtUtc;
        s.Clock.Advance(TimeSpan.FromMinutes(2));
        var emptyReplace = await importHandler.Handle(new ImportPageMarkdownCommand(doc.Id, "", BlockImportModes.Replace), default);
        Assert.True(emptyReplace.IsSuccess);
        Assert.Empty(emptyReplace.Value!);
        Assert.Equal(originalUpdated, doc.UpdatedAtUtc);

        var first = await importHandler.Handle(
            new ImportPageMarkdownCommand(doc.Id, "# Intro\n\nParagraph one", BlockImportModes.Replace),
            default
        );
        Assert.True(first.IsSuccess);
        Assert.Equal(2, first.Value!.Count);

        var native = await nativeExportHandler.Handle(new ExportPageNativeQuery(doc.Id), default);
        Assert.True(native.IsSuccess);
        Assert.DoesNotContain("\"marks\":[]", native.Value!);

        var appended = await importHandler.Handle(
            new ImportPageMarkdownCommand(doc.Id, "## Next\n\nParagraph two", BlockImportModes.Append),
            default
        );
        Assert.True(appended.IsSuccess);
        Assert.Equal(4, appended.Value!.Count);

        var exported = await exportHandler.Handle(new ExportPageMarkdownQuery(doc.Id), default);
        Assert.True(exported.IsSuccess);
        Assert.Contains("# Intro", exported.Value!.Markdown);
        Assert.Contains("## Next", exported.Value.Markdown);

        var replaced = await importHandler.Handle(new ImportPageMarkdownCommand(doc.Id, "Fresh start", BlockImportModes.Replace), default);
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
    public async Task ApplyBatch_rebalances_internally_without_exposing_sortKeys_or_incrementing_sibling_versions()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var longKeyA = new string('0', SortKeys.RebalanceThreshold) + "1";
        var longKeyB = new string('0', SortKeys.RebalanceThreshold) + "2";
        var blockA = Block.Create(doc.Id, null, BlockTypes.Paragraph, """{"spans":[]}""", "", longKeyA);
        var blockB = Block.Create(doc.Id, null, BlockTypes.Paragraph, """{"spans":[]}""", "", longKeyB);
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
                        Content: Json("""{"spans":[{"text":"Middle"}]}""")
                    ),
                ]
            ),
            default
        );

        Assert.True(result.IsSuccess);
        var inserted = Assert.Single(result.Value!.Results);
        var mid = blocks.Blocks.Single(b => b.Id == inserted.BlockId);
        Assert.True(string.CompareOrdinal(blockA.SortKey, mid.SortKey) < 0);
        Assert.True(string.CompareOrdinal(mid.SortKey, blockB.SortKey) < 0);
        Assert.Equal(1, blockA.Version);
        Assert.Equal(1, blockB.Version);
    }

    [Fact]
    public async Task ImportMarkdown_rejects_oversized_block_without_replacing_existing_content()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var importHandler = new ImportPageMarkdownCommandHandler(access, blocks, s.UnitOfWork, s.Clock);

        var seed = await importHandler.Handle(new ImportPageMarkdownCommand(doc.Id, "Keep me", BlockImportModes.Replace), default);
        Assert.True(seed.IsSuccess);

        var hugeMarkdown = "```txt\n" + new string('x', Block.MaxContentJsonLength + 1024) + "\n```";
        var failed = await importHandler.Handle(new ImportPageMarkdownCommand(doc.Id, hugeMarkdown, BlockImportModes.Replace), default);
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
        var importResult = await importHandler.Handle(new ImportPageMarkdownCommand(doc.Id, "Hello", BlockImportModes.Replace), default);
        Assert.False(importResult.IsSuccess);
        Assert.Equal(CommonErrors.ConcurrencyConflict.Code, importResult.Error!.Code);
    }

    [Fact]
    public async Task ApplyBatch_treats_redundant_child_delete_after_parent_delete_as_idempotent()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var parent = Block.Create(doc.Id, null, BlockTypes.Quote, """{"spans":[]}""", "", SortKeys.First());
        var child = Block.Create(doc.Id, parent.Id, BlockTypes.Paragraph, """{"spans":[]}""", "", SortKeys.First());
        blocks.Blocks.AddRange([parent, child]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var result = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Delete,
                        BlockId: parent.Id.ToString(),
                        BaseVersion: 1,
                        ExpectedDescendants: [new BlockVersionExpectation(child.Id, 1)]
                    ),
                    new BlockOpRequest(BlockOpNames.Delete, BlockId: child.Id.ToString(), BaseVersion: 1),
                ]
            ),
            default
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(2, result.Value!.Results.Count);
        Assert.Empty(blocks.Blocks);
    }

    [Fact]
    public async Task ApplyBatch_moves_block_across_sibling_containers_and_keeps_order()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var containerA = Block.Create(doc.Id, null, BlockTypes.Quote, """{"spans":[]}""", "", SortKeys.Between(null, "m"));
        var containerB = Block.Create(doc.Id, null, BlockTypes.Toggle, """{"spans":[]}""", "", SortKeys.Between("m", null));
        var childA = Block.Create(doc.Id, containerA.Id, BlockTypes.Paragraph, """{"spans":[{"text":"A"}]}""", "A", SortKeys.First());
        var childB = Block.Create(doc.Id, containerB.Id, BlockTypes.Paragraph, """{"spans":[{"text":"B"}]}""", "B", SortKeys.First());
        blocks.Blocks.AddRange([containerA, containerB, childA, childB]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var result = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Move,
                        BlockId: childA.Id.ToString(),
                        ParentBlockId: containerB.Id.ToString(),
                        AfterBlockId: childB.Id.ToString(),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(containerB.Id, childA.ParentBlockId);
        Assert.Equal(2, childA.Version);
        Assert.True(string.CompareOrdinal(childB.SortKey, childA.SortKey) < 0);
        Assert.Equal(1, childB.Version);
    }

    [Fact]
    public async Task ApplyBatch_delete_parent_conflicts_when_child_was_modified()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var parent = Block.Create(doc.Id, null, BlockTypes.Toggle, """{"spans":[{"text":"Parent"}]}""", "Parent", SortKeys.First());
        var child = Block.Create(doc.Id, parent.Id, BlockTypes.Paragraph, """{"spans":[{"text":"Child"}]}""", "Child", SortKeys.First());
        blocks.Blocks.AddRange([parent, child]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var updateChild = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Update,
                        BlockId: child.Id.ToString(),
                        Content: Json("""{"spans":[{"text":"Updated"}]}"""),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );
        Assert.True(updateChild.IsSuccess);

        var staleDelete = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Delete,
                        BlockId: parent.Id.ToString(),
                        BaseVersion: 1,
                        ExpectedDescendants: [new BlockVersionExpectation(child.Id, 1)]
                    ),
                ]
            ),
            default
        );

        Assert.False(staleDelete.IsSuccess);
        Assert.Equal(BlockErrors.VersionConflict.Code, staleDelete.Error!.Code);
        Assert.Equal(2, blocks.Blocks.Count);
    }

    [Fact]
    public async Task ApplyBatch_delete_parent_conflicts_when_child_was_inserted()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var parent = Block.Create(doc.Id, null, BlockTypes.Toggle, """{"spans":[{"text":"Parent"}]}""", "Parent", SortKeys.First());
        var child = Block.Create(doc.Id, parent.Id, BlockTypes.Paragraph, """{"spans":[{"text":"Child"}]}""", "Child", SortKeys.First());
        blocks.Blocks.AddRange([parent, child]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var insertChild = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        Type: BlockTypes.Paragraph,
                        ParentBlockId: parent.Id.ToString(),
                        AfterBlockId: child.Id.ToString(),
                        Content: Json("""{"spans":[{"text":"New child"}]}""")
                    ),
                ]
            ),
            default
        );
        Assert.True(insertChild.IsSuccess);

        var staleDelete = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Delete,
                        BlockId: parent.Id.ToString(),
                        BaseVersion: 1,
                        ExpectedDescendants: [new BlockVersionExpectation(child.Id, 1)]
                    ),
                ]
            ),
            default
        );

        Assert.False(staleDelete.IsSuccess);
        Assert.Equal(BlockErrors.VersionConflict.Code, staleDelete.Error!.Code);
        Assert.Equal(3, blocks.Blocks.Count);
    }

    [Fact]
    public async Task ApplyBatch_delete_parent_conflicts_when_child_was_moved_in_or_out()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var parent = Block.Create(
            doc.Id,
            null,
            BlockTypes.Toggle,
            """{"spans":[{"text":"Parent"}]}""",
            "Parent",
            SortKeys.Between(null, "m")
        );
        var child = Block.Create(doc.Id, parent.Id, BlockTypes.Paragraph, """{"spans":[{"text":"Child"}]}""", "Child", SortKeys.First());
        var outsider = Block.Create(
            doc.Id,
            null,
            BlockTypes.Paragraph,
            """{"spans":[{"text":"Outsider"}]}""",
            "Outsider",
            SortKeys.Between("m", null)
        );
        blocks.Blocks.AddRange([parent, child, outsider]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var moveIn = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Move,
                        BlockId: outsider.Id.ToString(),
                        ParentBlockId: parent.Id.ToString(),
                        AfterBlockId: child.Id.ToString(),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );
        Assert.True(moveIn.IsSuccess);

        var staleAfterMoveIn = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Delete,
                        BlockId: parent.Id.ToString(),
                        BaseVersion: 1,
                        ExpectedDescendants: [new BlockVersionExpectation(child.Id, 1)]
                    ),
                ]
            ),
            default
        );
        Assert.False(staleAfterMoveIn.IsSuccess);
        Assert.Equal(BlockErrors.VersionConflict.Code, staleAfterMoveIn.Error!.Code);

        var moveOut = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Move,
                        BlockId: outsider.Id.ToString(),
                        ParentBlockId: null,
                        AfterBlockId: parent.Id.ToString(),
                        BaseVersion: 2
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Move,
                        BlockId: child.Id.ToString(),
                        ParentBlockId: null,
                        AfterBlockId: parent.Id.ToString(),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );
        Assert.True(moveOut.IsSuccess, $"{moveOut.Error?.Code}: {moveOut.Error?.Message}");

        var staleAfterMoveOut = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Delete,
                        BlockId: parent.Id.ToString(),
                        BaseVersion: 1,
                        ExpectedDescendants: [new BlockVersionExpectation(child.Id, 1)]
                    ),
                ]
            ),
            default
        );
        Assert.False(staleAfterMoveOut.IsSuccess);
        Assert.Equal(BlockErrors.VersionConflict.Code, staleAfterMoveOut.Error!.Code);
    }

    [Fact]
    public async Task ApplyBatch_allows_moving_child_out_then_deleting_parent_in_same_batch()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var parent = Block.Create(doc.Id, null, BlockTypes.Toggle, """{"spans":[{"text":"Parent"}]}""", "Parent", SortKeys.First());
        var survivingChild = Block.Create(
            doc.Id,
            parent.Id,
            BlockTypes.Paragraph,
            """{"spans":[{"text":"Keep"}]}""",
            "Keep",
            SortKeys.Between(null, "m")
        );
        var deletedChild = Block.Create(
            doc.Id,
            parent.Id,
            BlockTypes.Paragraph,
            """{"spans":[{"text":"Drop"}]}""",
            "Drop",
            SortKeys.Between("m", null)
        );
        blocks.Blocks.AddRange([parent, survivingChild, deletedChild]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var result = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Move,
                        BlockId: survivingChild.Id.ToString(),
                        ParentBlockId: null,
                        AfterBlockId: parent.Id.ToString(),
                        BaseVersion: 1
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Delete,
                        BlockId: parent.Id.ToString(),
                        BaseVersion: 1,
                        ExpectedDescendants: [new BlockVersionExpectation(deletedChild.Id, 1)]
                    ),
                ]
            ),
            default
        );

        Assert.True(result.IsSuccess);
        var remaining = Assert.Single(blocks.Blocks);
        Assert.Equal(survivingChild.Id, remaining.Id);
        Assert.Null(remaining.ParentBlockId);
    }

    [Fact]
    public async Task Update_only_batch_preserves_noop_versions_and_rejects_unknown_or_foreign_ids()
    {
        var (s, _, blocks, access, doc, other) = Setup();
        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var content = Json("""{"spans":[]}""");
        var block = Block.Create(doc.Id, null, BlockTypes.Paragraph, content.GetRawText(), "", SortKeys.First());
        var foreign = Block.Create(other.Id, null, BlockTypes.Paragraph, content.GetRawText(), "", SortKeys.First());
        blocks.Blocks.AddRange([block, foreign]);
        var updated = doc.UpdatedAtUtc;
        s.Clock.Advance(TimeSpan.FromMinutes(1));

        var op = new BlockOpRequest(BlockOpNames.Update, $" {block.Id:N} ", Content: content, BaseVersion: 1);
        var noop = await handler.Handle(new(doc.Id, [op, op]), default);
        Assert.True(noop.IsSuccess);
        Assert.All(noop.Value!.Results, result => Assert.Equal(1, result.Version));
        Assert.Equal(updated, noop.Value.PageUpdatedAtUtc);

        var wrongPage = await handler.Handle(new(doc.Id, [op with { BlockId = foreign.Id.ToString() }]), default);
        Assert.Equal(BlockErrors.NotFound, wrongPage.Error);
        var unknown = await handler.Handle(new(doc.Id, [op with { BlockId = "unknown" }]), default);
        Assert.Equal(BlockErrors.UnknownTempId("unknown").Code, unknown.Error!.Code);
        var stale = await handler.Handle(new(doc.Id, [op with { BaseVersion = 2 }, op with { BlockId = "unknown" }]), default);
        Assert.Equal(BlockErrors.VersionConflict, stale.Error);
    }

    [Fact]
    public async Task Update_only_batch_still_checks_the_full_page_limit()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var content = Json("""{"spans":[]}""");
        foreach (var key in SortKeys.EvenlySpaced(Block.MaxBlocksPerPage + 1))
        {
            blocks.Blocks.Add(Block.Create(doc.Id, null, BlockTypes.Paragraph, content.GetRawText(), "", key));
        }
        var op = new BlockOpRequest(BlockOpNames.Update, blocks.Blocks[0].Id.ToString(), Content: content, BaseVersion: 1);
        var result = await handler.Handle(new(doc.Id, [op]), default);
        Assert.Equal(BlockErrors.MaxBlocksExceeded, result.Error);
        Assert.False(Assert.Single(s.UnitOfWork.Transactions).Committed);
    }

    [Fact]
    public async Task ApplyBatch_still_allows_independent_edits_on_unrelated_blocks()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var blockA = Block.Create(doc.Id, null, BlockTypes.Paragraph, """{"spans":[{"text":"A"}]}""", "A", SortKeys.Between(null, "m"));
        var blockB = Block.Create(doc.Id, null, BlockTypes.Paragraph, """{"spans":[{"text":"B"}]}""", "B", SortKeys.Between("m", null));
        blocks.Blocks.AddRange([blockA, blockB]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var editA = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Update,
                        BlockId: blockA.Id.ToString(),
                        Content: Json("""{"spans":[{"text":"A2"}]}"""),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );
        var editB = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Update,
                        BlockId: blockB.Id.ToString(),
                        Content: Json("""{"spans":[{"text":"B2"}]}"""),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );

        Assert.True(editA.IsSuccess);
        Assert.True(editB.IsSuccess);
    }

    [Fact]
    public async Task ApplyBatch_rejects_duplicate_insert_when_client_block_id_already_exists()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var clientId = Guid.CreateVersion7();

        var first = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        BlockId: clientId.ToString(),
                        Type: BlockTypes.Paragraph,
                        Content: Json("""{"spans":[{"text":"Hello"}]}""")
                    ),
                ]
            ),
            default
        );
        Assert.True(first.IsSuccess);
        Assert.Equal(clientId, Assert.Single(blocks.Blocks).Id);

        var retry = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        BlockId: clientId.ToString(),
                        Type: BlockTypes.Paragraph,
                        Content: Json("""{"spans":[{"text":"Hello"}]}""")
                    ),
                ]
            ),
            default
        );
        Assert.False(retry.IsSuccess);
        Assert.Equal(BlockErrors.VersionConflict.Code, retry.Error!.Code);
        Assert.Single(blocks.Blocks);
    }

    [Fact]
    public void Validator_rejects_null_item_in_expected_descendants_without_throwing()
    {
        var validator = new ApplyBlockOpsCommandValidator();
        var command = new ApplyBlockOpsCommand(
            Guid.CreateVersion7(),
            [
                new BlockOpRequest(
                    BlockOpNames.Delete,
                    BlockId: Guid.CreateVersion7().ToString(),
                    BaseVersion: 1,
                    ExpectedDescendants: [null!]
                ),
            ]
        );

        var result = validator.Validate(command);
        Assert.False(result.IsValid);
    }

    [Fact]
    public async Task ApplyBatch_translates_cross_page_duplicate_pk_to_version_conflict()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        s.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException(), "PK_Blocks");
        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);

        var result = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Insert,
                        BlockId: Guid.CreateVersion7().ToString(),
                        Type: BlockTypes.Paragraph,
                        Content: Json("""{"spans":[{"text":"Hello"}]}""")
                    ),
                ]
            ),
            default
        );

        Assert.False(result.IsSuccess);
        Assert.Equal(BlockErrors.VersionConflict.Code, result.Error!.Code);
    }

    [Fact]
    public async Task ApplyBatch_cross_parent_move_updates_target_children_for_subsequent_ops()
    {
        var (s, _, blocks, access, doc, _) = Setup();
        var parent = Block.Create(
            doc.Id,
            null,
            BlockTypes.Toggle,
            """{"spans":[{"text":"Group"}],"collapsed":false}""",
            "Group",
            SortKeys.Between(null, "m")
        );
        var first = Block.Create(
            doc.Id,
            null,
            BlockTypes.Paragraph,
            """{"spans":[{"text":"First"}]}""",
            "First",
            SortKeys.Between("m", "s")
        );
        var second = Block.Create(
            doc.Id,
            null,
            BlockTypes.Paragraph,
            """{"spans":[{"text":"Second"}]}""",
            "Second",
            SortKeys.Between("s", null)
        );
        blocks.Blocks.AddRange([parent, first, second]);

        var handler = new ApplyBlockOpsCommandHandler(access, blocks, s.UnitOfWork, s.Clock);
        var result = await handler.Handle(
            new ApplyBlockOpsCommand(
                doc.Id,
                [
                    new BlockOpRequest(
                        BlockOpNames.Move,
                        BlockId: first.Id.ToString(),
                        ParentBlockId: parent.Id.ToString(),
                        AfterBlockId: null,
                        BaseVersion: 1
                    ),
                    new BlockOpRequest(
                        BlockOpNames.Move,
                        BlockId: second.Id.ToString(),
                        ParentBlockId: parent.Id.ToString(),
                        AfterBlockId: first.Id.ToString(),
                        BaseVersion: 1
                    ),
                ]
            ),
            default
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(parent.Id, first.ParentBlockId);
        Assert.Equal(parent.Id, second.ParentBlockId);
        Assert.True(string.CompareOrdinal(first.SortKey, second.SortKey) < 0);
    }
}
