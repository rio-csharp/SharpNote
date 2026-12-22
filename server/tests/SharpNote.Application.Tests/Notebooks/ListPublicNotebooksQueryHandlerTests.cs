using SharpNote.Application.Notebooks.ListPublicNotebooks;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class ListPublicNotebooksQueryHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task Public_list_ignores_private_and_trashed_notebooks_and_hides_pin()
    {
        var older = _scenario.AddNotebook(NotebookVisibility.Public, "old", "Old", _scenario.Clock.Now.AddMinutes(1));
        older.SetPinned(true);
        var newer = _scenario.AddNotebook(NotebookVisibility.Public, "new", "New", _scenario.Clock.Now.AddMinutes(10));
        _scenario.AddNotebook("priv", "Private");
        var trashed = _scenario.AddNotebook(NotebookVisibility.Public, "gone", "Gone");
        trashed.MoveToTrash(_scenario.Clock.Now.AddMinutes(20));

        var result = await new ListPublicNotebooksQueryHandler(_scenario.Notebooks).Handle(
            new ListPublicNotebooksQuery(1, 12),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        Assert.Equal([newer.Id, older.Id], result.Value!.Items.Select(item => item.Id).ToArray());
        Assert.All(result.Value.Items, item => Assert.Null(item.IsPinned));
    }
}
