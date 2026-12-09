using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.RenameNotebook;

namespace SharpNote.Application.Tests.Notebooks;

public class RenameNotebookCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task The_owner_sets_the_slug_explicitly()
    {
        var notebook = _scenario.AddNotebook("notes", "Notes");

        var result = await Handle(notebook.Id, "  My-New-Notes  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("my-new-notes", result.Value!.Slug);
        Assert.Equal("my-new-notes", notebook.Slug);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task A_slug_ending_with_digits_is_kept_verbatim()
    {
        var notebook = _scenario.AddNotebook("notes", "Notes");

        var result = await Handle(notebook.Id, "  Notes-7  ");

        Assert.True(result.IsSuccess);
        Assert.Equal("notes-7", result.Value!.Slug);
        Assert.Equal("notes-7", notebook.Slug);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Renaming_to_the_current_slug_is_a_no_op()
    {
        var notebook = _scenario.AddNotebook("notes");

        var result = await Handle(notebook.Id, "NOTES");

        Assert.True(result.IsSuccess);
        Assert.Equal("notes", result.Value!.Slug);
        Assert.Equal(DateTimeOffset.UnixEpoch, notebook.UpdatedAtUtc);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task A_slug_used_by_another_of_my_notebooks_is_a_conflict()
    {
        _scenario.AddNotebook("notes");
        var notebook = _scenario.AddNotebook("draft", "Draft");

        var result = await Handle(notebook.Id, "notes");

        Assert.Equal(NotebookErrors.SlugTaken, result.Error);
        Assert.Equal("draft", notebook.Slug);
    }

    [Fact]
    public async Task Slug_taken_by_another_owner_does_not_conflict()
    {
        var other = _scenario.AddUser("sam");
        _scenario.AddNotebook("notes", ownerId: other.Id);
        var notebook = _scenario.AddNotebook("draft", "Draft");

        var result = await Handle(notebook.Id, "notes");

        Assert.True(result.IsSuccess);
        Assert.Equal("notes", notebook.Slug);
    }

    [Fact]
    public async Task A_slug_taken_between_the_check_and_the_insert_is_a_conflict()
    {
        var notebook = _scenario.AddNotebook("draft", "Draft");
        _scenario.UnitOfWork.OnSave = () => _scenario.Notebooks.Seed(_scenario.AddNotebook("notes"));
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException());

        var result = await Handle(notebook.Id, "notes");

        Assert.Equal(NotebookErrors.SlugTaken, result.Error);
    }

    [Fact]
    public async Task A_concurrent_notebook_change_returns_a_conflict()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Handle(notebook.Id, "renamed");

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    [Fact]
    public async Task A_notebook_in_the_trash_cannot_be_renamed()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id, "renamed");

        Assert.Equal(NotebookErrors.InTrash, result.Error);
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook("notes", ownerId: other.Id);

        var result = await Handle(notebook.Id, "renamed");

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    private Task<Result<NotebookResponse>> Handle(Guid notebookId, string slug) =>
        new RenameNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.UnitOfWork,
            TimeProvider.System
        ).Handle(new RenameNotebookCommand(notebookId, slug), CancellationToken.None);
}
