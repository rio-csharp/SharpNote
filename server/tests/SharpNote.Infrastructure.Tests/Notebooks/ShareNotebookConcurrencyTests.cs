using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SharpNote.Application;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Common.Messaging;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.ShareNotebook;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Notebooks;

public class ShareNotebookConcurrencyTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 8, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_racing_duplicate_share_returns_the_original_grant()
    {
        var (owner, recipient, notebook) = await SeedAsync();

        await using var context = database.CreateContext();
        var racingUnitOfWork = new RacingUnitOfWork(new UnitOfWork(context, new PostgreSqlDbExceptionTranslator()), () =>
            InsertCompetingShare(notebook.Id, recipient)
        );

        await using var provider = BuildProvider(context, owner.Id, racingUnitOfWork);
        var handler = provider.GetRequiredService<IRequestHandler<ShareNotebookCommand, Result<NotebookShareResponse>>>();

        var result = await handler.Handle(new ShareNotebookCommand(notebook.Id, recipient.UserName), CancellationToken.None);

        Assert.True(result.IsSuccess);
        Assert.Equal(recipient.UserName, result.Value!.Recipient);
        Assert.Equal(BaseTime, result.Value.GrantedAtUtc);

        await using var verifyContext = database.CreateContext();
        var persisted = await verifyContext
            .NotebookShares.AsNoTracking()
            .Where(share => share.NotebookId == notebook.Id && share.RecipientId == recipient.Id)
            .ToListAsync();

        var share = Assert.Single(persisted);
        Assert.Equal(BaseTime, share.GrantedAtUtc);
    }

    private static ServiceProvider BuildProvider(SharpNoteDbContext context, Guid ownerId, IUnitOfWork unitOfWork) =>
        new ServiceCollection()
            .AddSharpNoteApplication()
            .AddSingleton<ICurrentUserAccessor>(new StubCurrentUser(ownerId))
            .AddSingleton<IUserRepository>(new UserRepository(context))
            .AddSingleton<INotebookRepository>(new NotebookRepository(context))
            .AddSingleton<INotebookShareRepository>(new NotebookShareRepository(context))
            .AddSingleton(unitOfWork)
            .AddSingleton<TimeProvider>(new FixedTimeProvider(BaseTime.AddMinutes(5)))
            .BuildServiceProvider();

    private async Task<(User Owner, User Recipient, Notebook Notebook)> SeedAsync()
    {
        database.SkipIfUnavailable();

        var suffix = Guid.CreateVersion7().ToString("N")[..12];
        var owner = User.Create($"o_{suffix}", $"o_{suffix}@example.com", "Owner", "hash", BaseTime);
        var recipient = User.Create($"r_{suffix}", $"r_{suffix}@example.com", "Recipient", "hash", BaseTime);
        var notebook = Notebook.Create(owner.Id, "Shared Notes", null, null, $"notes-{suffix}", BaseTime);

        await using var context = database.CreateContext();
        context.Users.AddRange(owner, recipient);
        context.Notebooks.Add(notebook);
        await context.SaveChangesAsync();

        return (owner, recipient, notebook);
    }

    private void InsertCompetingShare(Guid notebookId, User recipient)
    {
        using var racingContext = database.CreateContext();
        racingContext.NotebookShares.Add(NotebookShare.Create(notebookId, recipient.Id, BaseTime));
        racingContext.SaveChanges();
    }

    private sealed class StubCurrentUser(Guid userId) : ICurrentUserAccessor
    {
        public Guid? UserId { get; } = userId;
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
