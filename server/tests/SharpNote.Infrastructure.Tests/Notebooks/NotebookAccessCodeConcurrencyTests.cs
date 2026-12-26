using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.ChangeNotebookVisibility;
using SharpNote.Application.Notebooks.DeleteNotebook;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Application.Notebooks.RestoreNotebook;
using SharpNote.Application.Notebooks.ShareNotebook;
using SharpNote.Application.Notebooks.TrashNotebook;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Notebooks;

public class NotebookAccessCodeConcurrencyTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    [Fact]
    public async Task Publishing_clears_access_code_atomically_and_blocks_issuance_under_lock()
    {
        database.SkipIfUnavailable();

        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var owner = User.Create($"o_{suffix}", $"o_{suffix}@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Notes", null, null, $"notes-{suffix}", now);
        var protector = TestAccessCodeProtector.Create();
        var accessCode = NotebookAccessCode.Issue(
            notebook.Id,
            protector.Protect(notebook.Id, AccessCode.Parse("0123-4567-89AB-CDEF")),
            now
        );

        await using (var seedContext = database.CreateContext())
        {
            seedContext.AddRange(owner, notebook, accessCode);
            await seedContext.SaveChangesAsync();
        }

        await using (var publishContext = database.CreateContext())
        {
            await using var provider = BuildProvider(publishContext, owner.Id, protector);
            var publish = provider.GetRequiredService<IRequestHandler<ChangeNotebookVisibilityCommand, Result<NotebookResponse>>>();
            var published = await publish.Handle(new ChangeNotebookVisibilityCommand(notebook.Id, "public"), CancellationToken.None);
            Assert.True(published.IsSuccess);
        }

        await using (var issueContext = database.CreateContext())
        {
            await using var provider = BuildProvider(issueContext, owner.Id, protector);
            var issue = provider.GetRequiredService<IRequestHandler<IssueNotebookAccessCodeCommand, Result<NotebookAccessCodeResponse>>>();
            var issued = await issue.Handle(new IssueNotebookAccessCodeCommand(notebook.Id), CancellationToken.None);
            Assert.Equal(NotebookErrors.PublicAccessCodeNotAllowed, issued.Error);
        }

        await using var verifyContext = database.CreateContext();
        Assert.Null(await verifyContext.NotebookAccessCodes.SingleOrDefaultAsync(code => code.NotebookId == notebook.Id));
    }

    [Fact]
    public async Task Trashing_revokes_shares_and_access_code_and_blocks_new_share()
    {
        database.SkipIfUnavailable();

        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var owner = User.Create($"o_{suffix}", $"o_{suffix}@example.com", "Owner", "hash", now);
        var recipient = User.Create($"r_{suffix}", $"r_{suffix}@example.com", "Reader", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Notes", null, null, $"notes-{suffix}", now);
        notebook.SetPinned(true);
        var share = NotebookShare.Create(notebook.Id, recipient.Id, now);
        var protector = TestAccessCodeProtector.Create();
        var accessCode = NotebookAccessCode.Issue(
            notebook.Id,
            protector.Protect(notebook.Id, AccessCode.Parse("0123-4567-89AB-CDEF")),
            now
        );

        await using (var seedContext = database.CreateContext())
        {
            seedContext.AddRange(owner, recipient, notebook, share, accessCode);
            await seedContext.SaveChangesAsync();
        }

        await using (var trashContext = database.CreateContext())
        {
            await using var provider = BuildProvider(trashContext, owner.Id, protector);
            var trash = provider.GetRequiredService<IRequestHandler<TrashNotebookCommand, Result>>();
            Assert.True((await trash.Handle(new TrashNotebookCommand(notebook.Id), CancellationToken.None)).IsSuccess);
        }

        await using (var shareContext = database.CreateContext())
        {
            await using var provider = BuildProvider(shareContext, owner.Id, protector);
            var shareHandler = provider.GetRequiredService<IRequestHandler<ShareNotebookCommand, Result<NotebookShareResponse>>>();
            Assert.Equal(
                NotebookErrors.InTrash,
                (await shareHandler.Handle(new ShareNotebookCommand(notebook.Id, recipient.UserName), CancellationToken.None)).Error
            );
        }

        await using var verifyContext = database.CreateContext();
        var reloaded = await verifyContext.Notebooks.SingleAsync(n => n.Id == notebook.Id);
        Assert.True(reloaded.IsTrashed);
        Assert.False(reloaded.IsPinned);
        Assert.Equal(NotebookVisibility.Private, reloaded.Visibility);
        Assert.Empty(await verifyContext.NotebookShares.Where(s => s.NotebookId == notebook.Id).ToListAsync());
        Assert.Null(await verifyContext.NotebookAccessCodes.SingleOrDefaultAsync(c => c.NotebookId == notebook.Id));
    }

    [Fact]
    public async Task Restored_notebook_cannot_be_deleted_by_a_stale_delete()
    {
        database.SkipIfUnavailable();

        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var owner = User.Create($"o_{suffix}", $"o_{suffix}@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Notes", null, null, $"notes-{suffix}", now);
        notebook.MoveToTrash(now);

        await using (var seedContext = database.CreateContext())
        {
            seedContext.AddRange(owner, notebook);
            await seedContext.SaveChangesAsync();
        }

        var protector = TestAccessCodeProtector.Create();
        await using (var restoreContext = database.CreateContext())
        {
            await using var provider = BuildProvider(restoreContext, owner.Id, protector);
            var restore = provider.GetRequiredService<IRequestHandler<RestoreNotebookCommand, Result<NotebookResponse>>>();
            Assert.True((await restore.Handle(new RestoreNotebookCommand(notebook.Id), CancellationToken.None)).IsSuccess);
        }

        await using (var deleteContext = database.CreateContext())
        {
            await using var provider = BuildProvider(deleteContext, owner.Id, protector);
            var delete = provider.GetRequiredService<IRequestHandler<DeleteNotebookCommand, Result>>();
            Assert.Equal(
                NotebookErrors.NotInTrash,
                (await delete.Handle(new DeleteNotebookCommand(notebook.Id), CancellationToken.None)).Error
            );
        }

        await using var verifyContext = database.CreateContext();
        Assert.NotNull(await verifyContext.Notebooks.SingleOrDefaultAsync(n => n.Id == notebook.Id));
    }

    private static ServiceProvider BuildProvider(SharpNoteDbContext context, Guid ownerId, IAccessCodeProtector protector) =>
        new ServiceCollection()
            .AddSharpNoteApplication()
            .AddSingleton<ICurrentUserAccessor>(new StubCurrentUser(ownerId))
            .AddSingleton<IUserRepository>(new UserRepository(context))
            .AddSingleton<INotebookRepository>(new NotebookRepository(context))
            .AddSingleton<INotebookShareRepository>(new NotebookShareRepository(context))
            .AddSingleton<INotebookAccessRepository>(new NotebookAccessRepository(context))
            .AddSingleton<IMediaAssetRepository>(new MediaAssetRepository(context))
            .AddSingleton<IAccessCodeGenerator>(new AccessCodeGenerator())
            .AddSingleton(protector)
            .AddSingleton<IUnitOfWork>(new UnitOfWork(context, new PostgreSqlDbExceptionTranslator()))
            .AddSingleton(TimeProvider.System)
            .BuildServiceProvider();

    private sealed class StubCurrentUser(Guid userId) : ICurrentUserAccessor
    {
        public Guid? UserId { get; } = userId;
    }
}
