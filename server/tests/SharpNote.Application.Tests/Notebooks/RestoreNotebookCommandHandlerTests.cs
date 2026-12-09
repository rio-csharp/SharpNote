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
    public async Task Restoring_keeps_the_slug_but_does_not_republish_the_notebook()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "my-notes");
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.False(notebook.IsTrashed);
        Assert.Equal("my-notes", result.Value!.Slug);
        Assert.Equal("private", result.Value.Visibility);
        Assert.False(notebook.IsPubliclyReadable);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Restoring_an_active_notebook_is_a_no_op()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.False(notebook.IsTrashed);
        Assert.Equal(DateTimeOffset.UnixEpoch, notebook.UpdatedAtUtc);
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook(ownerId: other.Id);
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
        Assert.True(notebook.IsTrashed);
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
        new RestoreNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.UnitOfWork,
            TimeProvider.System
        ).Handle(new RestoreNotebookCommand(notebookId), CancellationToken.None);
}
