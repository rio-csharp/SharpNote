using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Notebooks;

public class NotebookAccessCodeConcurrencyTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    [Fact]
    public async Task A_stale_rotation_returns_conflict_without_overwriting_the_committed_code()
    {
        database.SkipIfUnavailable();

        var now = DateTimeOffset.UtcNow;
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var owner = User.Create($"o_{suffix}", $"o_{suffix}@example.com", "Owner", "hash", now);
        var notebook = Notebook.Create(owner.Id, "Notes", null, $"notes-{suffix}", now, NotebookVisibility.Private);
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

        var committedCode = AccessCode.Parse("ZYXW-VTSR-QPNM-KJHG");
        var committedProtected = protector.Protect(notebook.Id, committedCode);
        await using var context = database.CreateContext();
        var racingUnitOfWork = new RacingUnitOfWork(new UnitOfWork(context, new SqlServerDbExceptionTranslator()), () =>
        {
            using var racingContext = database.CreateContext();
            var competingCode = racingContext.NotebookAccessCodes.Single(code => code.Id == accessCode.Id);
            competingCode.Rotate(committedProtected, now.AddMinutes(1));
            Assert.Equal(1, racingContext.SaveChanges());
        });

        var handler = new IssueNotebookAccessCodeCommandHandler(
            new StubCurrentUser(owner.Id),
            new UserRepository(context),
            new NotebookRepository(context),
            new NotebookAccessRepository(context),
            new AccessSecretService(protector),
            racingUnitOfWork,
            TimeProvider.System
        );

        var result = await handler.Handle(new IssueNotebookAccessCodeCommand(notebook.Id), CancellationToken.None);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Null(result.Value);

        await using var verifyContext = database.CreateContext();
        var persisted = await verifyContext.NotebookAccessCodes.SingleAsync(code => code.Id == accessCode.Id);
        Assert.Equal(committedProtected, persisted.ProtectedCode);
    }

    private sealed class StubCurrentUser(Guid userId) : ICurrentUserAccessor
    {
        public Guid? UserId { get; } = userId;
    }
}
