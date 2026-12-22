using Microsoft.EntityFrameworkCore;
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
        var page = Page.Create(nbOld.Id, null, PageKind.Document, "Fresh", "fresh", SortKeys.First(), t0.AddHours(1));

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

        var aOlder = Page.Create(nbA.Id, null, PageKind.Document, "A1", "a1", SortKeys.First(), t0.AddMinutes(30));
        var aNewest = Page.Create(nbA.Id, null, PageKind.Document, "A2", "a2", SortKeys.Between(aOlder.SortKey, null), t0.AddHours(2));
        var bMid = Page.Create(nbB.Id, null, PageKind.Document, "B1", "b1", SortKeys.First(), t0.AddHours(1));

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
    public async Task Block_version_concurrency_token_rejects_stale_concurrent_update()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"blk_{suffix}", $"blk_{suffix}@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Blocks", null, null, $"blk-{suffix}", now);
        var page = Page.Create(notebook.Id, null, PageKind.Document, "Doc", "doc", SortKeys.First(), now);
        var block = Block.Create(page.Id, null, BlockTypes.Paragraph, """{"spans":[]}""", "", SortKeys.First(), now);

        await using (var seed = database.CreateContext())
        {
            seed.Users.Add(owner);
            seed.Notebooks.Add(notebook);
            seed.Pages.Add(page);
            seed.Blocks.Add(block);
            await seed.SaveChangesAsync();
        }

        await using var ctxA = database.CreateContext();
        await using var ctxB = database.CreateContext();

        var blockA = (await new BlockRepository(ctxA).ListByPageAsync(page.Id, CancellationToken.None)).Single();
        var blockB = (await new BlockRepository(ctxB).ListByPageAsync(page.Id, CancellationToken.None)).Single();

        blockA.Update(BlockTypes.Paragraph, """{"spans":[{"text":"A","marks":[]}]}""", "A", now.AddSeconds(1));
        await new UnitOfWork(ctxA, new PostgreSqlDbExceptionTranslator()).SaveChangesAsync(CancellationToken.None);

        blockB.Update(BlockTypes.Paragraph, """{"spans":[{"text":"B","marks":[]}]}""", "B", now.AddSeconds(2));
        var uowB = new UnitOfWork(ctxB, new PostgreSqlDbExceptionTranslator());
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => uowB.SaveChangesAsync(CancellationToken.None));
    }
}
