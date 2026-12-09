using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ChangeNotebookVisibility;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class ChangeNotebookVisibilityCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task The_owner_publishes_a_private_notebook_and_clears_its_access_code()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddAccessCode(notebook);

        var result = await Handle(notebook.Id, "public");

        Assert.True(result.IsSuccess);
        Assert.Equal("public", result.Value!.Visibility);
        Assert.True(notebook.IsPubliclyReadable);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
        Assert.Equal([notebook.Id], _scenario.Access.DeletedAccessCodeNotebookIds);
        Assert.Null(await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None));
    }

    [Fact]
    public async Task The_owner_makes_a_public_notebook_private_again()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public);

        var result = await Handle(notebook.Id, "Private");

        Assert.True(result.IsSuccess);
        Assert.Equal("private", result.Value!.Visibility);
        Assert.False(notebook.IsPubliclyReadable);
    }

    [Fact]
    public async Task An_unlisted_style_value_is_rejected()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Handle(notebook.Id, "unlisted");

        Assert.Equal(NotebookErrors.InvalidVisibility, result.Error);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task A_notebook_in_the_trash_cannot_change_visibility()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id, "public");

        Assert.Equal(NotebookErrors.InTrash, result.Error);
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook(ownerId: other.Id);

        var result = await Handle(notebook.Id, "public");

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task A_concurrent_notebook_change_returns_a_conflict()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Handle(notebook.Id, "public");

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    private Task<Result<NotebookResponse>> Handle(Guid notebookId, string visibility) =>
        new ChangeNotebookVisibilityCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.Access,
            _scenario.UnitOfWork,
            TimeProvider.System
        ).Handle(new ChangeNotebookVisibilityCommand(notebookId, visibility), CancellationToken.None);
}
