using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ListNotebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class ListNotebooksQueryHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task Owned_list_orders_pinned_first_then_activity_desc_and_includes_is_pinned()
    {
        var older = _scenario.AddNotebook("old", "Old", _scenario.Clock.Now.AddMinutes(1));
        older.SetPinned(true);
        var newer = _scenario.AddNotebook("new", "New", _scenario.Clock.Now.AddMinutes(10));

        var result = await Handle(NotebookListScope.Active);

        Assert.True(result.IsSuccess);
        Assert.Equal([older.Id, newer.Id], result.Value!.Items.Select(item => item.Id).ToArray());
        Assert.True(result.Value.Items[0].IsPinned);
        Assert.False(result.Value.Items[1].IsPinned);
        Assert.Null(result.Value.Items[0].TrashedAtUtc);
    }

    [Fact]
    public async Task Trash_list_includes_trashed_at_and_omits_is_pinned()
    {
        var trashed = _scenario.AddNotebook("trashed", "Trashed");
        trashed.MoveToTrash(_scenario.Clock.Now.AddMinutes(5));

        var result = await Handle(NotebookListScope.Trash);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!.Items);
        Assert.Equal(trashed.Id, item.Id);
        Assert.Equal(trashed.TrashedAtUtc, item.TrashedAtUtc);
        Assert.Null(item.IsPinned);
    }

    [Fact]
    public async Task Search_filters_title_and_description_only()
    {
        _scenario.AddNotebook("slug-only", "Plain", description: "Has English grammar");
        _scenario.AddNotebook("unrelated", "Other", description: "Nothing here");

        var result = await Handle(NotebookListScope.Active, search: "  english  ");

        Assert.Single(result.Value!.Items);
        Assert.Equal("Plain", result.Value.Items[0].Title);
    }

    private Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(
        NotebookListScope scope,
        int page = 1,
        int pageSize = 12,
        string? search = null
    ) =>
        new ListNotebooksQueryHandler(_scenario.CurrentUserService, _scenario.Notebooks).Handle(
            new ListNotebooksQuery(scope, page, pageSize, search),
            CancellationToken.None
        );
}
