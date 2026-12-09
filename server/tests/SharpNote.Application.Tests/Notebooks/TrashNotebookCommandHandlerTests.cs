using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.TrashNotebook;

namespace SharpNote.Application.Tests.Notebooks;

public class TrashNotebookCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task The_owner_moves_a_notebook_to_the_trash()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.True(notebook.IsTrashed);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
        Assert.True(Assert.Single(_scenario.UnitOfWork.Transactions).Committed);
    }

    [Fact]
    public async Task Trashing_a_trashed_notebook_is_idempotent()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(DateTimeOffset.UnixEpoch, notebook.TrashedAtUtc);
    }

    [Fact]
    public async Task Trash_keeps_the_slug_reserved()
    {
        var notebook = _scenario.AddNotebook("notes");
        await Handle(notebook.Id);

        Assert.True(await _scenario.Notebooks.SlugExistsAsync(_scenario.Owner.Id, "notes", CancellationToken.None));
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook(ownerId: other.Id);

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
        Assert.False(notebook.IsTrashed);
    }

    [Fact]
    public async Task A_concurrent_notebook_change_returns_a_conflict()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Handle(notebook.Id);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.False(Assert.Single(_scenario.UnitOfWork.Transactions).Committed);
        Assert.Empty(_scenario.Access.DeletedAccessCodeNotebookIds);
    }

    private Task<Result> Handle(Guid notebookId) =>
        new TrashNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.Shares,
            _scenario.Access,
            _scenario.UnitOfWork,
            TimeProvider.System
        ).Handle(new TrashNotebookCommand(notebookId), CancellationToken.None);
}
