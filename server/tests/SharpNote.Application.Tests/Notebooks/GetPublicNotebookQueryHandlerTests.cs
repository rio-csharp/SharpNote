using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.GetPublicNotebook;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class GetPublicNotebookQueryHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task A_public_notebook_is_readable_anonymously_by_user_name_and_slug()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "my-notes", "My Notes");

        var result = await Handle("tom", "my-notes");

        Assert.True(result.IsSuccess);
        Assert.Equal(notebook.Id, result.Value!.Id);
        Assert.Equal("tom", result.Value.OwnerUserName);
        Assert.Equal("public", result.Value.Visibility);
    }

    [Fact]
    public async Task A_private_notebook_is_not_found_before_any_metadata_is_disclosed()
    {
        _scenario.AddNotebook("my-notes", "My Notes");

        var result = await Handle("tom", "my-notes");

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task A_public_notebook_in_the_trash_is_not_found()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "my-notes");
        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle("tom", "my-notes");

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task An_old_slug_is_not_found()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "old-slug");
        notebook.ChangeSlug("new-slug", DateTimeOffset.UnixEpoch);

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "old-slug")).Error);
        Assert.True((await Handle("tom", "new-slug")).IsSuccess);
    }

    [Fact]
    public async Task The_lookup_ignores_the_case_of_the_user_name_and_the_slug()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "my-notes");

        var result = await Handle("  TOM  ", "My-Notes");

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public async Task An_unknown_owner_is_not_found()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "my-notes");

        var result = await Handle("sam", "my-notes");

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    private Task<Result<NotebookResponse>> Handle(string userName, string slug) =>
        new GetPublicNotebookQueryHandler(_scenario.Users, _scenario.Notebooks).Handle(
            new GetPublicNotebookQuery(userName, slug),
            CancellationToken.None
        );
}
