using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Tests.Persistence;

public class RepositoryIntegrationTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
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
            var shares = new NotebookShareRepository(read);
            var access = new NotebookAccessRepository(read);

            Assert.True(await notebooks.SlugExistsAsync(owner.Id, notebook.Slug, CancellationToken.None));
            Assert.NotNull(await notebooks.FindBySlugAsync(owner.Id, notebook.Slug, CancellationToken.None));
            Assert.Equal(1, await notebooks.CountOwnedAsync(owner.Id, NotebookListScope.Active, "My", CancellationToken.None));
            Assert.Single(
                await notebooks.ListOwnedAsync(
                    owner.Id,
                    NotebookListScope.Active,
                    "My",
                    NotebookSort.TitleAsc,
                    0,
                    10,
                    CancellationToken.None
                )
            );

            var pending = await shares.ListPendingInvitationsAsync(reader.Id, [reader.UserName, reader.Email], CancellationToken.None);
            Assert.Single(pending);
            Assert.False(await shares.IsSharedWithAsync(notebook.Id, reader.Id, CancellationToken.None));

            var trackedShare = await shares.FindByIdAsync(notebook.Id, share.Id, CancellationToken.None);
            trackedShare!.Claim(reader.Id);
            await read.SaveChangesAsync();

            Assert.True(await shares.IsSharedWithAsync(notebook.Id, reader.Id, CancellationToken.None));
            Assert.NotNull(await shares.FindAsync(notebook.Id, reader.Id, CancellationToken.None));
            Assert.Equal(1, await shares.CountSharedWithAsync(reader.Id, null, CancellationToken.None));
            Assert.Single(await shares.ListSharedWithAsync(reader.Id, null, NotebookSort.UpdatedDesc, 0, 10, CancellationToken.None));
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
}
