using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.DeleteNotebook;

namespace SharpNote.Application.Tests.Notebooks;

public class DeleteNotebookCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task A_trashed_notebook_is_deleted_permanently()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.Empty(_scenario.Notebooks.Notebooks);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
        Assert.True(Assert.Single(_scenario.UnitOfWork.Transactions).Committed);
    }

    [Fact]
    public async Task An_active_notebook_cannot_be_deleted_permanently()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotInTrash, result.Error);
        Assert.Single(_scenario.Notebooks.Notebooks);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Deleting_a_trashed_notebook_frees_its_slug()
    {
        var notebook = _scenario.AddNotebook("notes");
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);
        await Handle(notebook.Id);

        Assert.False(await _scenario.Notebooks.SlugExistsAsync(_scenario.Owner.Id, "notes", CancellationToken.None));
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook(ownerId: other.Id);
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
        Assert.Single(_scenario.Notebooks.Notebooks);
    }

    [Fact]
    public async Task A_concurrency_conflict_is_reported_as_conflict_instead_of_success()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Handle(notebook.Id);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.False(Assert.Single(_scenario.UnitOfWork.Transactions).Committed);
    }

    private Task<Result> Handle(Guid notebookId) =>
        new DeleteNotebookCommandHandler(_scenario.AccessResolver, _scenario.Notebooks, _scenario.UnitOfWork).Handle(
            new DeleteNotebookCommand(notebookId),
            CancellationToken.None
        );
}
