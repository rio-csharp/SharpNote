using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.UpdateNotebook;

namespace SharpNote.Application.Tests.Notebooks;

public class UpdateNotebookCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task The_owner_replaces_the_title_and_the_description()
    {
        var notebook = _scenario.AddNotebook("my-notes", "My Notes", description: "About notes");

        var result = await Handle(notebook.Id, "  Renamed  ", "  Rewritten  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("Renamed", result.Value!.Title);
        Assert.Equal("Rewritten", result.Value.Description);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Editing_the_title_keeps_the_existing_slug()
    {
        var notebook = _scenario.AddNotebook("my-notes", "My Notes");

        var result = await Handle(notebook.Id, "Something Else Entirely", null);

        Assert.Equal("my-notes", result.Value!.Slug);
        Assert.Equal("my-notes", notebook.Slug);
    }

    [Fact]
    public async Task A_blank_description_clears_it()
    {
        var notebook = _scenario.AddNotebook(description: "About notes");

        var result = await Handle(notebook.Id, "Notes", "  ");

        Assert.Null(result.Value!.Description);
        Assert.Null(notebook.Description);
    }

    [Fact]
    public async Task A_notebook_in_the_trash_cannot_be_edited()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id, "Renamed", null);

        Assert.Equal(NotebookErrors.InTrash, result.Error);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook(ownerId: other.Id);

        var result = await Handle(notebook.Id, "Renamed", null);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task An_unknown_notebook_is_not_found()
    {
        var result = await Handle(Guid.CreateVersion7(), "Renamed", null);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task A_concurrent_notebook_change_returns_a_conflict()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Handle(notebook.Id, "Renamed", null);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    private Task<Result<NotebookResponse>> Handle(Guid notebookId, string title, string? description) =>
        new UpdateNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.UnitOfWork,
            TimeProvider.System
        ).Handle(new UpdateNotebookCommand(notebookId, title, description), CancellationToken.None);
}
