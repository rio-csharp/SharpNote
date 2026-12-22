using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.RestoreNotebook;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class RestoreNotebookCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task Restoring_keeps_slug_and_updated_at_and_stays_private_and_unpinned()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "my-notes", updatedAtUtc: _scenario.Clock.Now.AddHours(1));
        notebook.SetPinned(true);
        var updatedBeforeTrash = notebook.UpdatedAtUtc;
        notebook.MoveToTrash(_scenario.Clock.Now.AddHours(2));

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.False(notebook.IsTrashed);
        Assert.Equal("my-notes", result.Value!.Slug);
        Assert.Equal("private", result.Value.Visibility);
        Assert.False(notebook.IsPinned);
        Assert.Equal(updatedBeforeTrash, notebook.UpdatedAtUtc);
    }

    [Fact]
    public async Task Restoring_an_active_notebook_is_a_no_op()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.False(notebook.IsTrashed);
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook(ownerId: other.Id);
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task A_concurrent_notebook_change_returns_a_conflict()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Handle(notebook.Id);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    private Task<Result<NotebookResponse>> Handle(Guid notebookId) =>
        new RestoreNotebookCommandHandler(_scenario.AccessResolver, _scenario.UnitOfWork).Handle(
            new RestoreNotebookCommand(notebookId),
            CancellationToken.None
        );
}
