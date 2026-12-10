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
            var uow = new UnitOfWork(seed, new SqlServerDbExceptionTranslator());
            users.Add(owner);
            users.Add(reader);
            await uow.SaveChangesAsync(CancellationToken.None);
        }

        await using (var verifyUsers = database.CreateContext())
        {
            var users = new UserRepository(verifyUsers);
            Assert.True(await users.EmailExistsAsync(owner.Email, CancellationToken.None));
            Assert.True(await users.UserNameExistsAsync(owner.UserName, CancellationToken.None));
            Assert.NotNull(await users.FindByIdAsync(owner.Id, CancellationToken.None));
            Assert.NotNull(await users.FindByEmailAsync(owner.Email, CancellationToken.None));
            Assert.NotNull(await users.FindByUserNameAsync(owner.UserName, CancellationToken.None));

            var loaded = (await users.FindByIdAsync(owner.Id, CancellationToken.None))!;
            loaded.ChangePasswordHash("rehashed");
            users.UpdatePasswordHash(loaded);
            await verifyUsers.SaveChangesAsync();
        }

        var notebook = Notebook.Create(owner.Id, "My Notes", "Desc", $"slug-{suffix}", now, NotebookVisibility.Private);
        var share = NotebookShare.Create(notebook.Id, reader.UserName, null, NotebookRole.Write, now);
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
            var uow = new UnitOfWork(write, new SqlServerDbExceptionTranslator());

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
            Assert.Equal(1, await notebookReadStore.CountOwnedAsync(owner.Id, NotebookListScope.Active, "My", CancellationToken.None));
            Assert.Single(
                await notebookReadStore.ListOwnedAsync(
                    owner.Id,
                    NotebookListScope.Active,
                    "My",
                    NotebookSort.TitleAsc,
                    0,
                    10,
                    CancellationToken.None
                )
            );

            var pending = await shareReadStore.ListPendingInvitationsAsync(
                reader.Id,
                [reader.UserName, reader.Email],
                CancellationToken.None
            );
            Assert.Single(pending);
            Assert.False(await shareReadStore.IsSharedWithAsync(notebook.Id, reader.Id, CancellationToken.None));

            var trackedShare = await shares.FindByIdAsync(notebook.Id, share.Id, CancellationToken.None);
            trackedShare!.Claim(reader.Id);
            await read.SaveChangesAsync();

            Assert.True(await shareReadStore.IsSharedWithAsync(notebook.Id, reader.Id, CancellationToken.None));
            Assert.NotNull(await shares.FindAsync(notebook.Id, reader.Id, CancellationToken.None));
            Assert.Equal(1, await shareReadStore.CountSharedWithAsync(reader.Id, null, CancellationToken.None));
            Assert.Single(
                await shareReadStore.ListSharedWithAsync(reader.Id, null, NotebookSort.UpdatedDesc, 0, 10, CancellationToken.None)
            );
            Assert.NotNull(await notebooks.FindAccessibleAsync(reader.Id, notebook.Id, CancellationToken.None));
            Assert.NotNull(await access.FindAccessCodeAsync(notebook.Id, CancellationToken.None));
        }

        await using (var conflict = database.CreateContext())
        {
            var uow = new UnitOfWork(conflict, new SqlServerDbExceptionTranslator());
            new NotebookRepository(conflict).Add(Notebook.Create(owner.Id, "Dup", null, notebook.Slug, now));
            await Assert.ThrowsAsync<UniqueConstraintViolationException>(() => uow.SaveChangesAsync(CancellationToken.None));
            uow.DiscardChanges();
        }
    }

    [Fact]
    public async Task Block_version_concurrency_token_rejects_stale_concurrent_update()
    {
        database.SkipIfUnavailable();

        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"blk_{suffix}", $"blk_{suffix}@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Blocks", null, $"blk-{suffix}", now);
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
        await new UnitOfWork(ctxA, new SqlServerDbExceptionTranslator()).SaveChangesAsync(CancellationToken.None);

        blockB.Update(BlockTypes.Paragraph, """{"spans":[{"text":"B","marks":[]}]}""", "B", now.AddSeconds(2));
        var uowB = new UnitOfWork(ctxB, new SqlServerDbExceptionTranslator());
        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => uowB.SaveChangesAsync(CancellationToken.None));
    }
}
