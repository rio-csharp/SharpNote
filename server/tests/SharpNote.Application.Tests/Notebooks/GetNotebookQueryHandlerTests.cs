using SharpNote.Application.Auth;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.GetNotebook;

namespace SharpNote.Application.Tests.Notebooks;

public class GetNotebookQueryHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task The_owner_reads_their_private_notebook()
    {
        var notebook = _scenario.AddNotebook("my-notes", "My Notes", description: "About notes");

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal("my-notes", result.Value!.Slug);
        Assert.Equal("About notes", result.Value.Description);
        Assert.Equal("private", result.Value.Visibility);
        Assert.Equal("owner", result.Value.AccessKind);
        Assert.Equal("tom", result.Value.OwnerUserName);
    }

    [Fact]
    public async Task A_shared_recipient_reads_with_shared_access_kind()
    {
        var notebook = _scenario.AddNotebook("shared-notes", "Shared Notes");
        var sam = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, sam);
        _scenario.CurrentUser.UserId = sam.Id;

        var result = await Handle(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal("shared", result.Value!.AccessKind);
        Assert.Equal("tom", result.Value.OwnerUserName);
    }

    [Fact]
    public async Task Another_owners_notebook_is_not_found()
    {
        var other = _scenario.AddUser("sam");
        var notebook = _scenario.AddNotebook(ownerId: other.Id);

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task A_notebook_in_the_trash_is_not_found()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(notebook.Id);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task A_caller_without_a_subject_is_unauthorized()
    {
        _scenario.CurrentUser.UserId = null;

        var result = await Handle(Guid.CreateVersion7());

        Assert.Equal(AuthErrors.InvalidToken, result.Error);
    }

    private Task<Result<NotebookReadResponse>> Handle(Guid notebookId) =>
        new GetNotebookQueryHandler(_scenario.AccessResolver).Handle(new GetNotebookQuery(notebookId), CancellationToken.None);
}
