using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Tests.Persistence;

public class RepositoryIntegrationTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    [Fact]
    public async Task Password_rehash_preserves_concurrent_profile_changes()
    {
        database.SkipIfUnavailable();

        var user = User.Create("rehash", "rehash@example.com", "Original", "legacy", DateTimeOffset.UtcNow);
        await using var profile = database.CreateContext();
        profile.Users.Add(user);
        await profile.SaveChangesAsync();

        await using var login = database.CreateContext();
        var users = new UserRepository(login);
        var snapshot = (await users.FindByEmailAsync(user.Email, CancellationToken.None))!;
        await profile
            .Users.Where(candidate => candidate.Id == user.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(u => u.DisplayName, "Edited"));

        snapshot.ChangePasswordHash("upgraded");
        users.UpdatePasswordHash(snapshot);
        await login.SaveChangesAsync();

        var saved = await profile.Users.AsNoTracking().SingleAsync(candidate => candidate.Id == user.Id);
        Assert.Equal("Edited", saved.DisplayName);
        Assert.Equal("upgraded", saved.PasswordHash);
    }

    [Fact]
    public async Task Repositories_and_unit_of_work_persist_query_and_translate_database_conflicts()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"own_{suffix}", $"own_{suffix}@example.com", "Owner", "hash", now);
        var reader = User.Create($"rdr_{suffix}", $"rdr_{suffix}@example.com", "Reader", "hash", now);

        await using (var seed = database.CreateContext())
        {
            var users = new UserRepository(seed);
            var uow = new UnitOfWork(seed, new PostgreSqlDbExceptionTranslator());
            users.Add(owner);
            users.Add(reader);
            await uow.SaveChangesAsync(CancellationToken.None);
        }

        var notebook = Notebook.Create(owner.Id, "My Notes", "Desc", "📘", $"slug-{suffix}", now);
        var share = NotebookShare.Create(notebook.Id, reader.Id, now);
        var protector = TestAccessCodeProtector.Create();
        var accessCode = NotebookAccessCode.Issue(
            notebook.Id,
            protector.Protect(notebook.Id, AccessCode.Parse("ABCD-EFGH-JKMN-PQRS")),
            now
        );

        await using (var write = database.CreateContext())
        {
            var notebooks = new NotebookRepository(write);
            var shares = new NotebookShareRepository(write);
            var access = new NotebookAccessRepository(write);
            var uow = new UnitOfWork(write, new PostgreSqlDbExceptionTranslator());

            notebooks.Add(notebook);
            shares.Add(share);
            access.AddAccessCode(accessCode);
            await uow.SaveChangesAsync(CancellationToken.None);
        }

        await using (var read = database.CreateContext())
        {
            var notebooks = new NotebookRepository(read);
            var notebookReadStore = new NotebookReadStore(read);
            var shares = new NotebookShareRepository(read);
            var shareReadStore = new NotebookShareReadStore(read);
            var access = new NotebookAccessRepository(read);

            Assert.True(await notebooks.SlugExistsAsync(owner.Id, notebook.Slug, CancellationToken.None));
            Assert.NotNull(await notebookReadStore.FindBySlugAsync(owner.Id, notebook.Slug, CancellationToken.None));
            Assert.NotNull(await notebooks.FindByTitleAsync(owner.Id, "  my notes  ", CancellationToken.None));
            Assert.Equal(1, await notebookReadStore.CountOwnedAsync(owner.Id, NotebookListScope.Active, "My", CancellationToken.None));
            Assert.Single(await notebookReadStore.ListOwnedAsync(owner.Id, NotebookListScope.Active, "My", 0, 10, CancellationToken.None));

            Assert.True(await shareReadStore.ExistsAsync(notebook.Id, reader.Id, CancellationToken.None));
            Assert.NotNull(await shares.FindAsync(notebook.Id, reader.Id, CancellationToken.None));
            Assert.Equal(1, await shareReadStore.CountSharedWithAsync(reader.Id, null, CancellationToken.None));
            Assert.Single(await shareReadStore.ListSharedWithAsync(reader.Id, null, 0, 10, CancellationToken.None));
            Assert.NotNull(await notebooks.FindAccessibleAsync(reader.Id, notebook.Id, CancellationToken.None));
            Assert.NotNull(await access.FindAccessCodeAsync(notebook.Id, CancellationToken.None));
        }

        // Duplicate slug fails with slug index name
        await using (var slugConflict = database.CreateContext())
        {
            var uow = new UnitOfWork(slugConflict, new PostgreSqlDbExceptionTranslator());
            new NotebookRepository(slugConflict).Add(Notebook.Create(owner.Id, "Dup Title", null, null, notebook.Slug, now));
            var ex = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => uow.SaveChangesAsync(CancellationToken.None));
            Assert.Equal("IX_Notebooks_OwnerId_Slug", ex.ConstraintName);
            uow.DiscardChanges();
        }

        // Case-insensitive duplicate title fails with expression index name
        await using (var titleConflict = database.CreateContext())
        {
            var uow = new UnitOfWork(titleConflict, new PostgreSqlDbExceptionTranslator());
            new NotebookRepository(titleConflict).Add(Notebook.Create(owner.Id, "my notes", null, null, $"other-{suffix}", now));
            var ex = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => uow.SaveChangesAsync(CancellationToken.None));
            Assert.Equal("IX_Notebooks_OwnerId_LowerTitle", ex.ConstraintName);
            uow.DiscardChanges();
        }
    }

    [Fact]
    public async Task Last_activity_uses_latest_active_page_and_falls_back_when_page_is_trashed()
    {
        database.SkipIfUnavailable();

        var t0 = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"act_{suffix}", $"act_{suffix}@example.com", "Owner", "hash", t0);
        var nbOld = Notebook.Create(owner.Id, "OldNB", null, null, $"old-{suffix}", t0);
        nbOld.ChangeVisibility(NotebookVisibility.Public, t0);
        var nbNew = Notebook.Create(owner.Id, "NewNB", null, null, $"new-{suffix}", t0.AddMinutes(10));
        nbNew.ChangeVisibility(NotebookVisibility.Public, t0.AddMinutes(10));
        var page = Page.Create(nbOld.Id, null, "Fresh", null, "fresh", SortKeys.First(), t0.AddHours(1));

        await using (var seed = database.CreateContext())
        {
            seed.AddRange(owner, nbOld, nbNew, page);
            await seed.SaveChangesAsync();
        }

        await using (var check = database.CreateContext())
        {
            var store = new NotebookReadStore(check);
            var owned = await store.ListOwnedAsync(owner.Id, NotebookListScope.Active, null, 0, 10, CancellationToken.None);
            Assert.Equal([nbOld.Id, nbNew.Id], owned.Select(x => x.Id).ToArray());
            Assert.Equal(t0.AddHours(1), owned[0].LastActivityAtUtc);

            var trackedPage = await check.Pages.SingleAsync(p => p.Id == page.Id);
            trackedPage.MoveToTrash(page.Id, t0.AddHours(2));
            await check.SaveChangesAsync();

            var afterTrash = await store.ListOwnedAsync(owner.Id, NotebookListScope.Active, null, 0, 10, CancellationToken.None);
            Assert.Equal([nbNew.Id, nbOld.Id], afterTrash.Select(x => x.Id).ToArray());
            Assert.Equal(t0, afterTrash[1].LastActivityAtUtc);
        }
    }

    [Fact]
    public async Task Last_activity_falls_back_to_second_newest_active_page_and_orders_before_pagination()
    {
        database.SkipIfUnavailable();

        var t0 = new DateTimeOffset(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"pag_{suffix}", $"pag_{suffix}@example.com", "Owner", "hash", t0);
        var nbA = Notebook.Create(owner.Id, $"NB_A {suffix}", null, null, $"a-{suffix}", t0);
        nbA.ChangeVisibility(NotebookVisibility.Public, t0);
        var nbB = Notebook.Create(owner.Id, $"NB_B {suffix}", null, null, $"b-{suffix}", t0.AddMinutes(10));
        nbB.ChangeVisibility(NotebookVisibility.Public, t0.AddMinutes(10));
        var nbC = Notebook.Create(owner.Id, $"NB_C {suffix}", null, null, $"c-{suffix}", t0.AddMinutes(20));
        nbC.ChangeVisibility(NotebookVisibility.Public, t0.AddMinutes(20));

        var aOlder = Page.Create(nbA.Id, null, "A1", null, "a1", SortKeys.First(), t0.AddMinutes(30));
        var aNewest = Page.Create(nbA.Id, null, "A2", null, "a2", SortKeys.Between(aOlder.SortKey, null), t0.AddHours(2));
        var bMid = Page.Create(nbB.Id, null, "B1", null, "b1", SortKeys.First(), t0.AddHours(1));

        await using (var seed = database.CreateContext())
        {
            seed.AddRange(owner, nbA, nbB, nbC, aOlder, aNewest, bMid);
            await seed.SaveChangesAsync();
        }

        await using (var check = database.CreateContext())
        {
            var store = new NotebookReadStore(check);

            // Global order by LastActivityAtUtc DESC: nbA (t+2h), nbB (t+1h), nbC (t+20m)
            var ownedPage1 = await store.ListOwnedAsync(owner.Id, NotebookListScope.Active, null, 0, 1, CancellationToken.None);
            var ownedPage2 = await store.ListOwnedAsync(owner.Id, NotebookListScope.Active, null, 1, 1, CancellationToken.None);
            var ownedPage3 = await store.ListOwnedAsync(owner.Id, NotebookListScope.Active, null, 2, 1, CancellationToken.None);
            Assert.Equal(nbA.Id, Assert.Single(ownedPage1).Id);
            Assert.Equal(t0.AddHours(2), ownedPage1[0].LastActivityAtUtc);
            Assert.Equal(nbB.Id, Assert.Single(ownedPage2).Id);
            Assert.Equal(t0.AddHours(1), ownedPage2[0].LastActivityAtUtc);
            Assert.Equal(nbC.Id, Assert.Single(ownedPage3).Id);
            Assert.Equal(t0.AddMinutes(20), ownedPage3[0].LastActivityAtUtc);

            // Public list also orders globally by LastActivityAtUtc DESC before pagination (nbA, nbB, nbC)
            var publicPage1 = await store.ListPublicAsync(suffix, 0, 1, CancellationToken.None);
            var publicPage3 = await store.ListPublicAsync(suffix, 2, 1, CancellationToken.None);
            Assert.Equal(nbA.Id, Assert.Single(publicPage1).Id);
            Assert.Equal(t0.AddHours(2), publicPage1[0].LastActivityAtUtc);
            Assert.Equal(nbC.Id, Assert.Single(publicPage3).Id);
            Assert.Equal(t0.AddMinutes(20), publicPage3[0].LastActivityAtUtc);

            // Trash nbA's newest page; LastActivityAtUtc must fall back to aOlder (t+30m), NOT nbA.UpdatedAtUtc (t0)
            var trackedNewest = await check.Pages.SingleAsync(p => p.Id == aNewest.Id);
            trackedNewest.MoveToTrash(aNewest.Id, t0.AddHours(3));
            await check.SaveChangesAsync();

            var afterTrash = await store.ListOwnedAsync(owner.Id, NotebookListScope.Active, null, 0, 3, CancellationToken.None);
            Assert.Equal([nbB.Id, nbA.Id, nbC.Id], afterTrash.Select(x => x.Id).ToArray());
            Assert.Equal(t0.AddMinutes(30), afterTrash[1].LastActivityAtUtc);
        }
    }

    [Fact]
    public async Task Update_targets_track_only_requested_blocks_on_the_page_and_see_unloaded_children()
    {
        database.SkipIfUnavailable();

        var now = DateTimeOffset.UtcNow;
        var owner = User.Create("targets", "targets@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Notes", null, null, "notes", now);
        var page = Page.Create(notebook.Id, null, "Doc", null, "doc", SortKeys.First(), now);
        var other = Page.Create(notebook.Id, null, "Other", null, "other", SortKeys.Between(page.SortKey, null), now);
        const string empty = """{"spans":[]}""";
        var parent = Block.Create(page.Id, null, BlockTypes.Quote, empty, "", SortKeys.First());
        var child = Block.Create(page.Id, parent.Id, BlockTypes.Paragraph, empty, "", SortKeys.First());
        var leaf = Block.Create(page.Id, null, BlockTypes.Paragraph, empty, "", SortKeys.Between(parent.SortKey, null));
        var foreign = Block.Create(other.Id, null, BlockTypes.Paragraph, empty, "", SortKeys.First());
        await using var db = database.CreateContext();
        db.AddRange(owner, notebook, page, other, parent, child, leaf, foreign);
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();

        var repository = new BlockRepository(db);
        var targets = await repository.ListUpdateTargetsAsync(page.Id, [parent.Id, leaf.Id, parent.Id, foreign.Id], default);

        Assert.Equal(2, targets.Count);
        Assert.Equal(2, db.ChangeTracker.Entries<Block>().Count());
        Assert.All(targets, target => Assert.Equal(3, target.PageBlockCount));
        Assert.True(targets.Single(target => target.Block.Id == parent.Id).HasChildren);
        var target = targets.Single(target => target.Block.Id == leaf.Id);
        Assert.False(target.HasChildren);
        target.Block.Update(BlockTypes.Paragraph, """{"spans":[{"text":"changed"}]}""", "changed");
        await db.SaveChangesAsync();
        db.ChangeTracker.Clear();
        Assert.Equal(2, (await db.Blocks.SingleAsync(block => block.Id == leaf.Id)).Version);
    }

    [Fact]
    public async Task Block_version_concurrency_token_rejects_stale_concurrent_update()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"blk_{suffix}", $"blk_{suffix}@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Blocks", null, null, $"blk-{suffix}", now);
        var page = Page.Create(notebook.Id, null, "Doc", null, "doc", SortKeys.First(), now);
        var block = Block.Create(page.Id, null, BlockTypes.Paragraph, """{"spans":[]}""", "", SortKeys.First());

        await using (var seed = database.CreateContext())
        {
            seed.Users.Add(owner);
            seed.Notebooks.Add(notebook);
            seed.Pages.Add(page);
            seed.Blocks.Add(block);
            await seed.SaveChangesAsync();
        }

        await using (var selfCheck = database.CreateContext())
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                selfCheck.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Blocks" SET "ParentBlockId" = {block.Id} WHERE "Id" = {block.Id}"""
                )
            );
            Assert.Equal("CK_Blocks_ParentBlockId_NotSelf", ex.ConstraintName);
        }

        await using var ctxA = database.CreateContext();
        await using var ctxB = database.CreateContext();

        var blockA = (await new BlockRepository(ctxA).ListByPageAsync(page.Id, CancellationToken.None)).Single();
        var blockB = (await new BlockRepository(ctxB).ListByPageAsync(page.Id, CancellationToken.None)).Single();

        Assert.True(blockA.Update(BlockTypes.Paragraph, """{"spans":[{"text":"A"}]}""", "A"));
        await new UnitOfWork(ctxA, new PostgreSqlDbExceptionTranslator()).SaveChangesAsync(CancellationToken.None);

        Assert.True(blockB.Update(BlockTypes.Paragraph, """{"spans":[{"text":"B"}]}""", "B"));
        var uowB = new UnitOfWork(ctxB, new PostgreSqlDbExceptionTranslator());
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => uowB.SaveChangesAsync(CancellationToken.None));
    }

    [Fact]
    public async Task User_storage_defaults_and_unique_media_storage_key_are_enforced_by_postgres()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 22, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var user = User.Create($"med_{suffix}", $"med_{suffix}@example.com", "Media", "hash", now);

        await using (var seed = database.CreateContext())
        {
            seed.Users.Add(user);
            await seed.SaveChangesAsync();
        }

        await using (var verify = database.CreateContext())
        {
            var persisted = await verify.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
            Assert.Equal(1_073_741_824L, persisted.StorageQuotaBytes);
            Assert.Equal(20_971_520L, persisted.MaxFileSizeBytes);
        }

        var key = $"media/{user.Id:N}/dup.png";
        await using (var mediaCtx = database.CreateContext())
        {
            mediaCtx.MediaAssets.Add(
                SharpNote.Domain.Media.MediaAsset.Create(
                    user.Id,
                    SharpNote.Domain.Media.MediaKind.Image,
                    key,
                    "1.png",
                    "image/png",
                    10,
                    "sha1",
                    now
                )
            );
            await mediaCtx.SaveChangesAsync();

            mediaCtx.MediaAssets.Add(
                SharpNote.Domain.Media.MediaAsset.Create(
                    user.Id,
                    SharpNote.Domain.Media.MediaKind.Image,
                    key,
                    "2.png",
                    "image/png",
                    10,
                    "sha2",
                    now
                )
            );
            var uow = new UnitOfWork(mediaCtx, new PostgreSqlDbExceptionTranslator());
            var ex = await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => uow.SaveChangesAsync(CancellationToken.None));
            Assert.Equal("IX_MediaAssets_StorageKey", ex.ConstraintName);
        }
    }

    [Fact]
    public async Task Page_constraints_self_fk_and_cascade_deletes_are_enforced_by_postgres()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"pgc_{suffix}", $"pgc_{suffix}@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Hierarchy", null, null, $"hier-{suffix}", now);
        var root = Page.Create(notebook.Id, null, "Root", "📁", "root", SortKeys.First(), now);
        var child = Page.Create(notebook.Id, root.Id, "Child", null, "child", SortKeys.First(), now);
        var grandChild = Page.Create(notebook.Id, child.Id, "GrandChild", null, "grandchild", SortKeys.First(), now);

        await using (var seed = database.CreateContext())
        {
            seed.AddRange(owner, notebook, root, child, grandChild);
            await seed.SaveChangesAsync();
        }

        // CK_Pages_NotSelfParent
        await using (var ctx = database.CreateContext())
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                ctx.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "Pages" SET "ParentId" = {root.Id} WHERE "Id" = {root.Id}""")
            );
            Assert.Equal("CK_Pages_NotSelfParent", ex.ConstraintName);
        }

        // CK_Pages_TrashMarkersTogether
        await using (var ctx = database.CreateContext())
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                ctx.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "Pages" SET "TrashedAtUtc" = {now} WHERE "Id" = {grandChild.Id}""")
            );
            Assert.Equal("CK_Pages_TrashMarkersTogether", ex.ConstraintName);
        }

        // CK_Pages_TrashRootParent
        await using (var ctx = database.CreateContext())
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                ctx.Database.ExecuteSqlInterpolatedAsync(
                    $"""UPDATE "Pages" SET "TrashedAtUtc" = {now}, "TrashedRootId" = {child.Id} WHERE "Id" = {child.Id}"""
                )
            );
            Assert.Equal("CK_Pages_TrashRootParent", ex.ConstraintName);
        }

        // Self-FK ON DELETE NO ACTION blocks deleting parent alone
        await using (var ctx = database.CreateContext())
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() =>
                ctx.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "Pages" WHERE "Id" = {root.Id}""")
            );
            Assert.Equal("23503", ex.SqlState);
        }

        // Deleting a trashed multi-level group together succeeds
        await using (var ctx = database.CreateContext())
        {
            var group = await ctx.Pages.Where(p => p.NotebookId == notebook.Id).ToListAsync();
            ctx.Pages.RemoveRange(group);
            await ctx.SaveChangesAsync();
        }

        // Deleting a notebook cascades through nested pages
        var cRoot = Page.Create(notebook.Id, null, "CRoot", null, "c-root", SortKeys.First(), now);
        var cChild = Page.Create(notebook.Id, cRoot.Id, "CChild", null, "c-child", SortKeys.First(), now);
        await using (var seed2 = database.CreateContext())
        {
            seed2.AddRange(cRoot, cChild);
            await seed2.SaveChangesAsync();
        }

        await using (var delNb = database.CreateContext())
        {
            var nb = await delNb.Notebooks.SingleAsync(n => n.Id == notebook.Id);
            delNb.Notebooks.Remove(nb);
            await delNb.SaveChangesAsync();
        }

        await using (var verify = database.CreateContext())
        {
            Assert.Equal(0, await verify.Pages.CountAsync(p => p.NotebookId == notebook.Id));
        }
    }

    [Fact]
    public async Task Page_hierarchy_ctes_tree_projection_and_trash_descendant_counts_work_on_postgres()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 13, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"cte_{suffix}", $"cte_{suffix}@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "CTE", null, null, $"cte-{suffix}", now);

        var root = Page.Create(notebook.Id, null, "Root", "📘", "root", "a", now);
        var child = Page.Create(notebook.Id, root.Id, "Child", null, "child", "a", now);
        var grand = Page.Create(notebook.Id, child.Id, "Grand", null, "grand", "a", now);
        var preTrashed = Page.Create(notebook.Id, child.Id, "PreTrashed", null, "pre-trashed", "b", now);
        preTrashed.MoveToTrash(preTrashed.Id, now.AddMinutes(1));

        await using (var seed = database.CreateContext())
        {
            seed.AddRange(owner, notebook, root, child, grand, preTrashed);
            await seed.SaveChangesAsync();
        }

        await using (var ctx = database.CreateContext())
        {
            var repo = new PageRepository(ctx, NullLogger<PageRepository>.Instance);
            var readStore = new PageReadStore(ctx);

            var treeItems = await readStore.ListTreeItemsAsync(notebook.Id, CancellationToken.None);
            Assert.Equal(3, treeItems.Count);
            Assert.Equal(new[] { root.Id, child.Id, grand.Id }.OrderBy(id => id).ToArray(), treeItems.Select(x => x.Id).ToArray());
            Assert.Null(treeItems.Single(x => x.Id == root.Id).ParentId);
            Assert.Equal(root.Id, treeItems.Single(x => x.Id == child.Id).ParentId);
            Assert.Equal(child.Id, treeItems.Single(x => x.Id == grand.Id).ParentId);

            var ancestors = await repo.GetAncestorChainAsync(notebook.Id, grand.Id, CancellationToken.None);
            Assert.Equal([grand.Id, child.Id, root.Id], ancestors);

            Assert.Empty(await repo.GetAncestorChainAsync(notebook.Id, Guid.CreateVersion7(), CancellationToken.None));
            Assert.Equal(3, await repo.GetSubtreeHeightAsync(notebook.Id, root.Id, CancellationToken.None));

            var subtree = await repo.ListActiveSubtreeAsync(notebook.Id, root.Id, CancellationToken.None);
            Assert.Equal(3, subtree.Count);

            // Trashing root cascades only to active descendants (child + grand), not preTrashed.
            foreach (var member in subtree)
            {
                member.MoveToTrash(root.Id, now.AddMinutes(2));
            }
            await ctx.SaveChangesAsync();

            var trashRoots = await readStore.ListTrashRootsAsync(notebook.Id, 0, 10, CancellationToken.None);
            Assert.Equal(2, trashRoots.Count);
            Assert.Equal(root.Id, trashRoots[0].Id);
            Assert.Equal(2, trashRoots[0].DescendantCount);
            Assert.Equal(preTrashed.Id, trashRoots[1].Id);
            Assert.Equal(0, trashRoots[1].DescendantCount);
        }

        // Corrupt cycle triggers InvalidOperationException in CTE helpers.
        var cycA = Page.Create(notebook.Id, null, "A", null, "cyc-a", "c", now);
        var cycB = Page.Create(notebook.Id, cycA.Id, "B", null, "cyc-b", "a", now);
        await using (var seedCycle = database.CreateContext())
        {
            seedCycle.AddRange(cycA, cycB);
            await seedCycle.SaveChangesAsync();
            await seedCycle.Database.ExecuteSqlInterpolatedAsync($"""UPDATE "Pages" SET "ParentId" = {cycB.Id} WHERE "Id" = {cycA.Id}""");
        }

        await using (var cycleCtx = database.CreateContext())
        {
            var repo = new PageRepository(cycleCtx, NullLogger<PageRepository>.Instance);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.GetAncestorChainAsync(notebook.Id, cycA.Id, CancellationToken.None)
            );
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.GetSubtreeHeightAsync(notebook.Id, cycA.Id, CancellationToken.None)
            );
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.ListActiveSubtreeAsync(notebook.Id, cycA.Id, CancellationToken.None)
            );
        }

        // Over-depth chain (11 levels) also triggers InvalidOperationException.
        await using (var seedDeep = database.CreateContext())
        {
            Guid? prevId = null;
            Guid leafId = Guid.Empty;
            Guid topId = Guid.Empty;
            for (var i = 1; i <= Page.MaxDepth + 1; i++)
            {
                var node = Page.Create(notebook.Id, prevId, $"D{i}", null, $"d-{i}", "z", now);
                seedDeep.Pages.Add(node);
                if (i == 1)
                {
                    topId = node.Id;
                }
                prevId = node.Id;
                leafId = node.Id;
            }
            await seedDeep.SaveChangesAsync();

            var repo = new PageRepository(seedDeep, NullLogger<PageRepository>.Instance);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.GetAncestorChainAsync(notebook.Id, leafId, CancellationToken.None)
            );
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.GetSubtreeHeightAsync(notebook.Id, topId, CancellationToken.None)
            );
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.ListActiveSubtreeAsync(notebook.Id, topId, CancellationToken.None)
            );
        }

        // Broken chain: active child pointing to a trashed parent.
        var brokenParent = Page.Create(notebook.Id, null, "BP", null, "bp", "m", now);
        var brokenChild = Page.Create(notebook.Id, brokenParent.Id, "BC", null, "bc", "a", now);
        await using (var seedBroken = database.CreateContext())
        {
            seedBroken.AddRange(brokenParent, brokenChild);
            await seedBroken.SaveChangesAsync();
            await seedBroken.Database.ExecuteSqlInterpolatedAsync(
                $"""UPDATE "Pages" SET "ParentId" = NULL, "TrashedAtUtc" = {now}, "TrashedRootId" = {brokenParent.Id} WHERE "Id" = {brokenParent.Id}"""
            );
            var repo = new PageRepository(seedBroken, NullLogger<PageRepository>.Instance);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                repo.GetAncestorChainAsync(notebook.Id, brokenChild.Id, CancellationToken.None)
            );
        }
    }
}
