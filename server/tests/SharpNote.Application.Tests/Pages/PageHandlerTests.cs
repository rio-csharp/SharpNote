using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Pages;
using SharpNote.Application.Pages.ChangePageSlug;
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
using SharpNote.Application.Pages.UpdatePage;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Application.Tests.Notebooks;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Tests.Pages;

public class PageHandlerTests
{
    private static (
        NotebookScenario Scenario,
        FakePageRepository Pages,
        PageAccessResolver Access,
        PageSlugAllocator SlugAllocator,
        Notebook Notebook
    ) Setup()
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
        var slugAllocator = new PageSlugAllocator(pages);
        var notebook = scenario.AddNotebook();

        return (scenario, pages, access, slugAllocator, notebook);
    }

    [Fact]
    public async Task CreatePage_supports_folder_and_document_nesting_and_auto_slug_deduplication()
    {
        var (s, pages, access, slugs, notebook) = Setup();
        var handler = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);

        var folderResult = await handler.Handle(new CreatePageCommand(notebook.Id, "Guides", null, "folder", null, null), default);
        Assert.True(folderResult.IsSuccess);
        Assert.Equal("folder", folderResult.Value!.Kind);
        Assert.Equal("guides", folderResult.Value.Slug);

        var docResult = await handler.Handle(
            new CreatePageCommand(notebook.Id, "Guides", folderResult.Value.Id, "document", null, null),
            default
        );
        Assert.True(docResult.IsSuccess);
        Assert.Equal("document", docResult.Value!.Kind);
        Assert.Equal("guides-2", docResult.Value.Slug);
        Assert.Equal(folderResult.Value.Id, docResult.Value.ParentId);

        var childUnderDoc = await handler.Handle(
            new CreatePageCommand(notebook.Id, "Nested", docResult.Value.Id, null, null, null),
            default
        );
        Assert.True(childUnderDoc.IsSuccess);
        Assert.Equal(docResult.Value.Id, childUnderDoc.Value!.ParentId);
    }

    [Fact]
    public async Task MovePage_reorders_and_rejects_cycles()
    {
        var (s, pages, access, slugs, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);
        var move = new MovePageCommandHandler(access, pages, s.UnitOfWork, s.Clock);

        var parent = (await create.Handle(new CreatePageCommand(notebook.Id, "Parent", null, "folder", "parent", null), default)).Value!;
        var child = (
            await create.Handle(new CreatePageCommand(notebook.Id, "Child", parent.Id, "document", "child", null), default)
        ).Value!;
        var sibling = (
            await create.Handle(new CreatePageCommand(notebook.Id, "Sibling", null, "document", "sibling", null), default)
        ).Value!;

        var cycle = await move.Handle(new MovePageCommand(parent.Id, child.Id, null), default);
        Assert.Equal(PageErrors.CycleDetected, cycle.Error);

        var movedToStart = await move.Handle(new MovePageCommand(sibling.Id, null, null), default);
        Assert.True(movedToStart.IsSuccess);

        var treeHandler = new GetNotebookPageTreeQueryHandler(access, pages);
        var tree = await treeHandler.Handle(new GetNotebookPageTreeQuery(notebook.Id), default);
        Assert.True(tree.IsSuccess);
        Assert.Equal(new[] { sibling.Id, parent.Id }, tree.Value!.Select(node => node.Id).ToArray());
        Assert.Single(tree.Value![1].Children);
        Assert.Equal(child.Id, tree.Value![1].Children[0].Id);
    }

    [Fact]
    public async Task Trash_restore_and_delete_operate_on_subtrees_and_reserve_slugs()
    {
        var (s, pages, access, slugs, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);
        var trash = new TrashPageCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var restore = new RestorePageCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var delete = new DeletePageCommandHandler(access, pages, s.UnitOfWork);
        var listTrash = new ListTrashedPagesQueryHandler(access, pages);

        var root = (await create.Handle(new CreatePageCommand(notebook.Id, "Root", null, "folder", "root", null), default)).Value!;
        var child = (await create.Handle(new CreatePageCommand(notebook.Id, "Child", root.Id, "document", "child", null), default)).Value!;
        var preTrashed = (await create.Handle(new CreatePageCommand(notebook.Id, "Old", root.Id, "document", "old", null), default)).Value!;

        s.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await trash.Handle(new TrashPageCommand(preTrashed.Id), default)).IsSuccess);

        s.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.True((await trash.Handle(new TrashPageCommand(root.Id), default)).IsSuccess);

        // Slug stays reserved while trashed.
        var duplicateSlug = await create.Handle(new CreatePageCommand(notebook.Id, "Another", null, "document", "root", null), default);
        Assert.Equal(PageErrors.SlugTaken, duplicateSlug.Error);

        // Trash list shows only trash roots (root and preTrashed), not cascaded child.
        var trashed = await listTrash.Handle(new ListTrashedPagesQuery(notebook.Id), default);
        Assert.True(trashed.IsSuccess);
        Assert.Equal(2, trashed.Value!.TotalCount);
        Assert.Equal(new[] { root.Id, preTrashed.Id }, trashed.Value.Items.Select(item => item.Id).ToArray());

        // Cannot restore or delete cascaded child directly.
        Assert.Equal(PageErrors.NotTrashRoot, (await restore.Handle(new RestorePageCommand(child.Id), default)).Error);
        Assert.Equal(PageErrors.NotTrashRoot, (await delete.Handle(new DeletePageCommand(child.Id), default)).Error);

        // Restoring preTrashed while root is still trashed promotes it to root level.
        var restoredPreTrashed = await restore.Handle(new RestorePageCommand(preTrashed.Id), default);
        Assert.True(restoredPreTrashed.IsSuccess);
        Assert.Null(restoredPreTrashed.Value!.ParentId);

        // Restoring root brings back root + child together.
        var restoredRoot = await restore.Handle(new RestorePageCommand(root.Id), default);
        Assert.True(restoredRoot.IsSuccess);
        Assert.False(pages.Pages.Single(p => p.Id == child.Id).IsTrashed);

        // Shared read-only recipients cannot trash or permanently delete pages.
        var reader = s.AddUser("alice");
        s.Shares.Seed(NotebookShare.Create(notebook.Id, reader.Id, s.Clock.GetUtcNow()));
        s.CurrentUser.UserId = reader.Id;
        Assert.False((await trash.Handle(new TrashPageCommand(root.Id), default)).IsSuccess);
        Assert.False((await delete.Handle(new DeletePageCommand(root.Id), default)).IsSuccess);

        // Owner can trash and permanently delete the page subtree.
        s.CurrentUser.UserId = s.Owner.Id;
        Assert.True((await trash.Handle(new TrashPageCommand(root.Id), default)).IsSuccess);
        Assert.True((await delete.Handle(new DeletePageCommand(root.Id), default)).IsSuccess);
        Assert.DoesNotContain(pages.Pages, p => p.Id == root.Id || p.Id == child.Id);
    }

    [Fact]
    public async Task Update_change_slug_and_public_read_work_as_expected()
    {
        var (s, pages, access, slugs, notebook) = Setup();
        notebook.ChangeVisibility(NotebookVisibility.Public, s.Clock.GetUtcNow());

        var create = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);
        var update = new UpdatePageCommandHandler(access, s.UnitOfWork, s.Clock);
        var changeSlug = new ChangePageSlugCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var get = new GetPageQueryHandler(access);
        var getByUrl = new GetPageByUrlQueryHandler(s.CurrentUserService, s.Users, s.Notebooks, s.ReadAccessEvaluator, pages);

        var created = (await create.Handle(new CreatePageCommand(notebook.Id, "Intro", null, "document", "intro", null), default)).Value!;

        var updated = await update.Handle(new UpdatePageCommand(created.Id, "Overview", true), default);
        Assert.True(updated.IsSuccess);
        Assert.Equal("Overview", updated.Value!.Title);
        Assert.True(updated.Value.IsArchived);

        var renamed = await changeSlug.Handle(new ChangePageSlugCommand(created.Id, "overview"), default);
        Assert.True(renamed.IsSuccess);
        Assert.Equal("overview", renamed.Value!.Slug);

        // Anonymous reader can read public notebook page by id and by url.
        s.CurrentUser.UserId = null;
        var anonById = await get.Handle(new GetPageQuery(created.Id), default);
        Assert.True(anonById.IsSuccess);

        var anonByUrl = await getByUrl.Handle(new GetPageByUrlQuery("tom", notebook.Slug, "overview"), default);
        Assert.True(anonByUrl.IsSuccess);
        Assert.Equal(created.Id, anonByUrl.Value!.Id);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RestorePage_keeps_the_original_sort_key_and_position_when_free(bool nested)
    {
        var (s, pages, access, slugs, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);
        var trash = new TrashPageCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var restore = new RestorePageCommandHandler(access, pages, s.UnitOfWork, s.Clock);

        Guid? parentId = nested
            ? (await create.Handle(new CreatePageCommand(notebook.Id, "Folder", null, "folder", "folder", null), default)).Value!.Id
            : null;
        var a = (await create.Handle(new CreatePageCommand(notebook.Id, "A", parentId, "document", "a", null), default)).Value!;
        var b = (await create.Handle(new CreatePageCommand(notebook.Id, "B", parentId, "document", "b", null), default)).Value!;
        var c = (await create.Handle(new CreatePageCommand(notebook.Id, "C", parentId, "document", "c", null), default)).Value!;
        Assert.True((await trash.Handle(new TrashPageCommand(b.Id), default)).IsSuccess);

        var restored = await restore.Handle(new RestorePageCommand(b.Id), default);
        Assert.True(restored.IsSuccess);
        Assert.Equal(parentId, restored.Value!.ParentId);
        Assert.Equal(b.SortKey, restored.Value.SortKey);
        var siblings = await pages.ListActiveSiblingsAsync(notebook.Id, parentId, default);
        Assert.Equal([a.Id, b.Id, c.Id], siblings.Select(page => page.Id));
    }

    [Fact]
    public async Task RestorePage_inserts_before_the_sibling_that_reused_its_sort_key()
    {
        var (s, pages, access, slugs, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);
        var trash = new TrashPageCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var restore = new RestorePageCommandHandler(access, pages, s.UnitOfWork, s.Clock);

        var a = (await create.Handle(new CreatePageCommand(notebook.Id, "A", null, "document", "a", null), default)).Value!;
        Assert.True((await trash.Handle(new TrashPageCommand(a.Id), default)).IsSuccess);

        var b = (await create.Handle(new CreatePageCommand(notebook.Id, "B", null, "document", "b", null), default)).Value!;
        Assert.Equal(a.SortKey, b.SortKey);
        var tail = (await create.Handle(new CreatePageCommand(notebook.Id, "Tail", null, "document", "tail", null), default)).Value!;

        var restoredA = await restore.Handle(new RestorePageCommand(a.Id), default);
        Assert.True(restoredA.IsSuccess);
        Assert.True(string.CompareOrdinal(restoredA.Value!.SortKey, b.SortKey) < 0);

        var between = await create.Handle(new CreatePageCommand(notebook.Id, "C", null, "document", "c", a.Id), default);
        Assert.True(between.IsSuccess);
        var siblings = await pages.ListActiveSiblingsAsync(notebook.Id, null, default);
        Assert.Equal([a.Id, between.Value!.Id, b.Id, tail.Id], siblings.Select(page => page.Id));
    }

    [Fact]
    public async Task CreatePage_and_MovePage_enforce_maximum_depth()
    {
        var (s, pages, access, slugs, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);
        var move = new MovePageCommandHandler(access, pages, s.UnitOfWork, s.Clock);

        Guid? parentId = null;
        var chain = new List<PageResponse>();
        for (var level = 1; level <= Page.MaxDepth; level++)
        {
            var created = await create.Handle(
                new CreatePageCommand(notebook.Id, $"L{level}", parentId, "folder", $"l-{level}", null),
                default
            );
            Assert.True(created.IsSuccess);
            chain.Add(created.Value!);
            parentId = created.Value!.Id;
        }

        var tooDeepCreate = await create.Handle(
            new CreatePageCommand(notebook.Id, "TooDeep", parentId, "document", "too-deep", null),
            default
        );
        Assert.Equal(PageErrors.MaxDepthExceeded, tooDeepCreate.Error);

        var root = (await create.Handle(new CreatePageCommand(notebook.Id, "Root", null, "folder", "r1", null), default)).Value!;
        var child = (await create.Handle(new CreatePageCommand(notebook.Id, "Child", root.Id, "document", "r2", null), default)).Value!;

        // Moving a 2-level subtree under level 9 would produce depth 11 > MaxDepth (10).
        var tooDeepMove = await move.Handle(new MovePageCommand(root.Id, chain[Page.MaxDepth - 2].Id, null), default);
        Assert.Equal(PageErrors.MaxDepthExceeded, tooDeepMove.Error);

        // Moving a 2-level subtree under level 8 produces depth 10 == MaxDepth (allowed).
        var validMove = await move.Handle(new MovePageCommand(root.Id, chain[Page.MaxDepth - 3].Id, null), default);
        Assert.True(validMove.IsSuccess);
        Assert.Equal(chain[Page.MaxDepth - 3].Id, validMove.Value!.ParentId);
        Assert.Equal(root.Id, pages.Pages.Single(p => p.Id == child.Id).ParentId);
    }

    [Fact]
    public async Task DeletePage_returns_conflict_if_page_still_exists_on_concurrency_error()
    {
        var (s, pages, access, slugs, notebook) = Setup();
        var create = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);
        var trash = new TrashPageCommandHandler(access, pages, s.UnitOfWork, s.Clock);
        var delete = new DeletePageCommandHandler(access, pages, s.UnitOfWork);

        var page = (await create.Handle(new CreatePageCommand(notebook.Id, "Temp", null, "document", "temp", null), default)).Value!;
        Assert.True((await trash.Handle(new TrashPageCommand(page.Id), default)).IsSuccess);

        s.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException("race"));
        s.UnitOfWork.OnSave = null;
        var conflict = await delete.Handle(new DeletePageCommand(page.Id), default);
        Assert.Equal(CommonErrors.ConcurrencyConflict, conflict.Error);

        // If another request actually deleted the page before the conflict, delete is idempotent.
        s.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException("already deleted"));
        s.UnitOfWork.OnSave = () => pages.Pages.Clear();
        var idempotent = await delete.Handle(new DeletePageCommand(page.Id), default);
        Assert.True(idempotent.IsSuccess);
    }

    [Fact]
    public async Task CreatePage_allocates_sequential_slug_beyond_hundred_and_for_max_length_titles()
    {
        var (s, pages, access, slugs, notebook) = Setup();
        var now = s.Clock.GetUtcNow();
        pages.Seed(Page.Create(notebook.Id, null, PageKind.Document, "中文", PageSlug.Fallback, "a", now));
        for (var suffix = 2; suffix <= 105; suffix++)
        {
            pages.Seed(
                Page.Create(notebook.Id, null, PageKind.Document, "中文", PageSlug.WithSuffix(PageSlug.Fallback, suffix), $"a{suffix}", now)
            );
        }

        var handler = new CreatePageCommandHandler(access, pages, slugs, s.UnitOfWork, s.Clock);
        var created = await handler.Handle(new CreatePageCommand(notebook.Id, "新页面", null, "document", null, null), default);
        Assert.True(created.IsSuccess);
        Assert.Equal("page-106", created.Value!.Slug);

        var longTitle = new string('a', PageSlug.MaxLength);
        var firstLong = await handler.Handle(new CreatePageCommand(notebook.Id, longTitle, null, "document", null, null), default);
        var secondLong = await handler.Handle(new CreatePageCommand(notebook.Id, longTitle, null, "document", null, null), default);
        Assert.True(firstLong.IsSuccess);
        Assert.True(secondLong.IsSuccess);
        Assert.Equal(PageSlug.WithSuffix(longTitle, 2), secondLong.Value!.Slug);
    }
}
