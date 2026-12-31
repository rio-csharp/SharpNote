using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.ChangePageIcon;
using SharpNote.Application.Pages.ChangePageSlug;
using SharpNote.Application.Pages.ChangePageTitle;
using SharpNote.Application.Pages.CreatePage;
using SharpNote.Application.Pages.DeletePage;
using SharpNote.Application.Pages.GetNotebookPageTree;
using SharpNote.Application.Pages.GetPage;
using SharpNote.Application.Pages.GetPageByUrl;
using SharpNote.Application.Pages.ListTrashedPages;
using SharpNote.Application.Pages.MovePage;
using SharpNote.Application.Pages.RestorePage;
using SharpNote.Application.Pages.Shared;
using SharpNote.Application.Pages.TrashPage;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Application.Tests.Notebooks;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Tests.Pages;

public class PageHandlerTests
{
    private static (NotebookScenario Scenario, FakePageRepository Pages, PageAccessResolver Access, Notebook Notebook) Setup()
    {
        var scenario = new NotebookScenario();
        var pages = new FakePageRepository();
        var previousOnSave = scenario.UnitOfWork.OnSave;
        scenario.UnitOfWork.OnSave = () =>
        {
            previousOnSave?.Invoke();
            pages.Commit();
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

        return (scenario, pages, access, notebook);
    }

    [Fact]
    public async Task CreatePage_supports_nesting_icons_and_random_suffix_auto_slug()
    {
        var (s, pages, access, notebook) = Setup();
        var handler = new CreatePageCommandHandler(access, pages, pages, s.UnitOfWork, s.Clock);

        var rootResult = await handler.Handle(new CreatePageCommand(notebook.Id, "Guides", null, "📚", null, null), default);
        Assert.True(rootResult.IsSuccess);
        Assert.Equal("📚", rootResult.Value!.Icon);
        Assert.Equal("guides", rootResult.Value.Slug);

        var duplicateResult = await handler.Handle(
            new CreatePageCommand(notebook.Id, "Guides", rootResult.Value.Id, null, null, null),
            default
        );
        Assert.True(duplicateResult.IsSuccess);
        Assert.Matches("^guides-[a-z0-9]{6}$", duplicateResult.Value!.Slug);
        Assert.Equal(rootResult.Value.Id, duplicateResult.Value.ParentId);

        var cjkResult = await handler.Handle(
            new CreatePageCommand(notebook.Id, "中文笔记", duplicateResult.Value.Id, null, null, null),
            default
        );
        Assert.True(cjkResult.IsSuccess);
        Assert.Matches("^page-[a-z0-9]{8}$", cjkResult.Value!.Slug);
        Assert.Equal(duplicateResult.Value.Id, cjkResult.Value.ParentId);
    }

    [Fact]
    public async Task CreatePage_retries_auto_slug_collisions_and_distinguishes_trashed_custom_slug()
    {
        var (s, pages, access, notebook) = Setup();
        var handler = new CreatePageCommandHandler(access, pages, pages, s.UnitOfWork, s.Clock);
        var trash = new TrashPageCommandHandler(access, pages, s.UnitOfWork, s.Clock);

        var existing = (await handler.Handle(new CreatePageCommand(notebook.Id, "Intro", null, null, "intro", null), default)).Value!;
        Assert.True((await trash.Handle(new TrashPageCommand(existing.Id), default)).IsSuccess);

        var trashedConflict = await handler.Handle(new CreatePageCommand(notebook.Id, "Other", null, null, "intro", null), default);
        Assert.Equal(PageErrors.SlugTakenInTrash, trashedConflict.Error);

        var attempts = 0;
        s.UnitOfWork.OnSave = () =>
        {
            attempts++;
            if (attempts == 1)
            {
                throw new UniqueConstraintViolationException(new InvalidOperationException("race"), "IX_Pages_NotebookId_Slug");
            }

            pages.Commit();
        };

        var retried = await handler.Handle(new CreatePageCommand(notebook.Id, "Intro", null, null, null, null), default);
        Assert.True(retried.IsSuccess);
        Assert.Equal(2, attempts);
        Assert.Matches("^intro-[a-z0-9]{6}$", retried.Value!.Slug);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "custom")]
    [InlineData("PK_Pages", null)]
    [InlineData("PK_Pages", "custom")]
    public async Task CreatePage_does_not_retry_or_report_a_slug_conflict_for_unrecognized_constraints(string? constraint, string? slug)
    {
        var (s, pages, access, notebook) = Setup();
        var handler = new CreatePageCommandHandler(access, pages, pages, s.UnitOfWork, s.Clock);
        s.UnitOfWork.OnSave = () => throw new UniqueConstraintViolationException(new InvalidOperationException(), constraint);

        var result = await handler.Handle(new CreatePageCommand(notebook.Id, "Intro", null, null, slug, null), default);

        Assert.Equal(1, s.UnitOfWork.SaveChangesCount);
        Assert.Equal(1, s.UnitOfWork.DiscardChangesCount);
        Assert.False(Assert.Single(s.UnitOfWork.Transactions).Committed);
        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    [Fact]
    public async Task MovePage_reorders_skips_cte_on_same_parent_handles_noop_and_rejects_cycles()
    {
        var (s, pages, access, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, pages, s.UnitOfWork, s.Clock);
        var move = new MovePageCommandHandler(access, pages, s.UnitOfWork);

        var parent = (await create.Handle(new CreatePageCommand(notebook.Id, "Parent", null, null, "parent", null), default)).Value!;
        var child = (await create.Handle(new CreatePageCommand(notebook.Id, "Child", parent.Id, null, "child", null), default)).Value!;
        var sibling = (await create.Handle(new CreatePageCommand(notebook.Id, "Sibling", null, null, "sibling", null), default)).Value!;

        var ancestorCallsBeforeReorder = pages.AncestorChainCalls;
        var heightCallsBeforeReorder = pages.SubtreeHeightCalls;

        // Move sibling to start of root: skips CTEs and preserves UpdatedAtUtc.
        s.Clock.Advance(TimeSpan.FromHours(1));
        var movedToStart = await move.Handle(new MovePageCommand(sibling.Id, null, null), default);
        Assert.True(movedToStart.IsSuccess);
        Assert.Equal(sibling.UpdatedAtUtc, movedToStart.Value!.UpdatedAtUtc);
        Assert.Equal(ancestorCallsBeforeReorder, pages.AncestorChainCalls);
        Assert.Equal(heightCallsBeforeReorder, pages.SubtreeHeightCalls);

        // Moving sibling to the exact same position is a no-op and does not save.
        var saveCount = 0;
        var previousOnSave = s.UnitOfWork.OnSave;
        s.UnitOfWork.OnSave = () =>
        {
            saveCount++;
            previousOnSave?.Invoke();
        };
        var noopMove = await move.Handle(new MovePageCommand(sibling.Id, null, null), default);
        Assert.True(noopMove.IsSuccess);
        Assert.Equal(0, saveCount);

        var cycle = await move.Handle(new MovePageCommand(parent.Id, child.Id, null), default);
        Assert.Equal(PageErrors.CycleDetected, cycle.Error);

        var treeHandler = new GetNotebookPageTreeQueryHandler(access, pages);
        var tree = await treeHandler.Handle(new GetNotebookPageTreeQuery(notebook.Id), default);
        Assert.True(tree.IsSuccess);
        Assert.Equal(new[] { sibling.Id, parent.Id }, tree.Value!.Select(node => node.Id).ToArray());
        Assert.Equal(child.Id, Assert.Single(tree.Value![1].Children).Id);
    }

    [Fact]
    public async Task Trash_restore_to_root_and_delete_with_expected_trashed_at_work_for_groups()
    {
        var (s, pages, access, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, pages, s.UnitOfWork, s.Clock);
        var trash = new TrashPageCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var restore = new RestorePageCommandHandler(access, pages, s.UnitOfWork);
        var delete = new DeletePageCommandHandler(access, pages, s.UnitOfWork);
        var listTrash = new ListTrashedPagesQueryHandler(access, pages);

        var root = (await create.Handle(new CreatePageCommand(notebook.Id, "Root", null, null, "root", null), default)).Value!;
        var child = (await create.Handle(new CreatePageCommand(notebook.Id, "Child", root.Id, null, "child", null), default)).Value!;
        var preTrashed = (await create.Handle(new CreatePageCommand(notebook.Id, "Old", root.Id, null, "old", null), default)).Value!;
        var tail = (await create.Handle(new CreatePageCommand(notebook.Id, "Tail", null, null, "tail", null), default)).Value!;

        s.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await trash.Handle(new TrashPageCommand(preTrashed.Id), default)).IsSuccess);

        s.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await trash.Handle(new TrashPageCommand(root.Id), default)).IsSuccess);

        var trashed = await listTrash.Handle(new ListTrashedPagesQuery(notebook.Id), default);
        Assert.True(trashed.IsSuccess);
        Assert.Equal(2, trashed.Value!.TotalCount);
        Assert.Equal(new[] { root.Id, preTrashed.Id }, trashed.Value.Items.Select(item => item.Id).ToArray());
        Assert.Equal(1, trashed.Value.Items[0].DescendantCount);
        Assert.Equal(0, trashed.Value.Items[1].DescendantCount);

        var rootTrashedAt = trashed.Value.Items[0].TrashedAtUtc;
        var preTrashedAt = trashed.Value.Items[1].TrashedAtUtc;

        // Cannot restore or delete cascaded child directly.
        Assert.Equal(PageErrors.NotTrashRoot, (await restore.Handle(new RestorePageCommand(child.Id), default)).Error);
        Assert.Equal(PageErrors.NotTrashRoot, (await delete.Handle(new DeletePageCommand(child.Id, rootTrashedAt), default)).Error);

        // Restoring root always appends to root level after tail.
        var restoredRoot = await restore.Handle(new RestorePageCommand(root.Id), default);
        Assert.True(restoredRoot.IsSuccess);
        Assert.Null(restoredRoot.Value!.ParentId);
        Assert.False(pages.Pages.Single(p => p.Id == child.Id).IsTrashed);
        Assert.Equal(root.Id, pages.Pages.Single(p => p.Id == child.Id).ParentId);
        var rootSiblings = await pages.ListActiveSiblingsAsync(notebook.Id, null, default);
        Assert.Equal([tail.Id, root.Id], rootSiblings.Select(p => p.Id));

        // Restoring an already active page is a no-op.
        var alreadyActive = await restore.Handle(new RestorePageCommand(root.Id), default);
        Assert.True(alreadyActive.IsSuccess);
        Assert.Equal([tail.Id, root.Id], (await pages.ListActiveSiblingsAsync(notebook.Id, null, default)).Select(p => p.Id));

        // Stale ExpectedTrashedAtUtc returns TrashEntryChanged (409).
        Assert.Equal(
            PageErrors.TrashEntryChanged,
            (await delete.Handle(new DeletePageCommand(preTrashed.Id, preTrashedAt.AddSeconds(-1)), default)).Error
        );

        // Shared read-only recipients cannot trash or permanently delete pages.
        var reader = s.AddUser("alice");
        s.Shares.Seed(NotebookShare.Create(notebook.Id, reader.Id, s.Clock.GetUtcNow()));
        s.CurrentUser.UserId = reader.Id;
        Assert.False((await trash.Handle(new TrashPageCommand(root.Id), default)).IsSuccess);
        Assert.False((await delete.Handle(new DeletePageCommand(preTrashed.Id, preTrashedAt), default)).IsSuccess);

        // Owner deletes preTrashed with exact ExpectedTrashedAtUtc.
        s.CurrentUser.UserId = s.Owner.Id;
        Assert.True((await delete.Handle(new DeletePageCommand(preTrashed.Id, preTrashedAt), default)).IsSuccess);
        Assert.DoesNotContain(pages.Pages, p => p.Id == preTrashed.Id);
    }

    [Fact]
    public async Task Change_title_icon_slug_and_public_read_work_as_expected()
    {
        var (s, pages, access, notebook) = Setup();
        notebook.ChangeVisibility(NotebookVisibility.Public, s.Clock.GetUtcNow());

        var create = new CreatePageCommandHandler(access, pages, pages, s.UnitOfWork, s.Clock);
        var changeTitle = new ChangePageTitleCommandHandler(access, s.UnitOfWork, s.Clock);
        var changeIcon = new ChangePageIconCommandHandler(access, s.UnitOfWork, s.Clock);
        var changeSlug = new ChangePageSlugCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var get = new GetPageQueryHandler(access);
        var getByUrl = new GetPageByUrlQueryHandler(s.CurrentUserService, s.Users, s.Notebooks, s.ReadAccessEvaluator, pages);

        var created = (await create.Handle(new CreatePageCommand(notebook.Id, "Intro", null, null, "intro", null), default)).Value!;

        var titled = await changeTitle.Handle(new ChangePageTitleCommand(created.Id, "Overview"), default);
        Assert.True(titled.IsSuccess);
        Assert.Equal("Overview", titled.Value!.Title);

        var iconed = await changeIcon.Handle(new ChangePageIconCommand(created.Id, "✨"), default);
        Assert.True(iconed.IsSuccess);
        Assert.Equal("✨", iconed.Value!.Icon);

        var clearedIcon = await changeIcon.Handle(new ChangePageIconCommand(created.Id, null), default);
        Assert.True(clearedIcon.IsSuccess);
        Assert.Null(clearedIcon.Value!.Icon);

        var renamed = await changeSlug.Handle(new ChangePageSlugCommand(created.Id, "overview"), default);
        Assert.True(renamed.IsSuccess);
        Assert.Equal("overview", renamed.Value!.Slug);

        s.CurrentUser.UserId = null;
        var anonById = await get.Handle(new GetPageQuery(created.Id), default);
        Assert.True(anonById.IsSuccess);

        var anonByUrl = await getByUrl.Handle(new GetPageByUrlQuery("tom", notebook.Slug, "overview"), default);
        Assert.True(anonByUrl.IsSuccess);
        Assert.Equal(created.Id, anonByUrl.Value!.Id);
    }

    [Fact]
    public async Task CreatePage_and_MovePage_enforce_maximum_depth()
    {
        var (s, pages, access, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, pages, s.UnitOfWork, s.Clock);
        var move = new MovePageCommandHandler(access, pages, s.UnitOfWork);

        Guid? parentId = null;
        var chain = new List<PageResponse>();
        for (var level = 1; level <= Page.MaxDepth; level++)
        {
            var created = await create.Handle(new CreatePageCommand(notebook.Id, $"L{level}", parentId, null, $"l-{level}", null), default);
            Assert.True(created.IsSuccess);
            chain.Add(created.Value!);
            parentId = created.Value!.Id;
        }

        var tooDeepCreate = await create.Handle(new CreatePageCommand(notebook.Id, "TooDeep", parentId, null, "too-deep", null), default);
        Assert.Equal(PageErrors.MaxDepthExceeded, tooDeepCreate.Error);

        var root = (await create.Handle(new CreatePageCommand(notebook.Id, "Root", null, null, "r1", null), default)).Value!;
        var child = (await create.Handle(new CreatePageCommand(notebook.Id, "Child", root.Id, null, "r2", null), default)).Value!;

        var tooDeepMove = await move.Handle(new MovePageCommand(root.Id, chain[Page.MaxDepth - 2].Id, null), default);
        Assert.Equal(PageErrors.MaxDepthExceeded, tooDeepMove.Error);

        var validMove = await move.Handle(new MovePageCommand(root.Id, chain[Page.MaxDepth - 3].Id, null), default);
        Assert.True(validMove.IsSuccess);
        Assert.Equal(chain[Page.MaxDepth - 3].Id, validMove.Value!.ParentId);
        Assert.Equal(root.Id, pages.Pages.Single(p => p.Id == child.Id).ParentId);
    }

    [Fact]
    public async Task DeletePage_returns_concurrency_conflict_on_save_failure()
    {
        var (s, pages, access, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, pages, s.UnitOfWork, s.Clock);
        var trash = new TrashPageCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var delete = new DeletePageCommandHandler(access, pages, s.UnitOfWork);

        var page = (await create.Handle(new CreatePageCommand(notebook.Id, "Temp", null, null, "temp", null), default)).Value!;
        Assert.True((await trash.Handle(new TrashPageCommand(page.Id), default)).IsSuccess);
        var trashedAt = pages.Pages.Single(p => p.Id == page.Id).TrashedAtUtc!.Value;

        s.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException("race"));
        s.UnitOfWork.OnSave = null;
        var conflict = await delete.Handle(new DeletePageCommand(page.Id, trashedAt), default);
        Assert.Equal(CommonErrors.ConcurrencyConflict, conflict.Error);
    }
}
