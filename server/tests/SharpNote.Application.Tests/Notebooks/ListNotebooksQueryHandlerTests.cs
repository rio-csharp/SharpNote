using SharpNote.Application.Auth;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ListNotebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class ListNotebooksQueryHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task The_active_list_contains_only_the_owners_untrashed_notebooks()
    {
        _scenario.AddNotebook("first", "First");
        var trashed = _scenario.AddNotebook("second", "Second");
        trashed.MoveToTrash(DateTimeOffset.UnixEpoch);
        var other = _scenario.AddUser("sam");
        _scenario.AddNotebook("third", "Third", ownerId: other.Id);

        var result = await Handle(NotebookListScope.Active, page: 1, pageSize: 20);

        Assert.True(result.IsSuccess);
        var item = Assert.Single(result.Value!.Items);
        Assert.Equal("first", item.Slug);
        Assert.Equal("tom", item.OwnerUserName);
        Assert.Equal(1, result.Value.TotalCount);
        Assert.Equal(1, result.Value.TotalPages);
    }

    [Fact]
    public async Task The_trash_list_contains_only_trashed_notebooks()
    {
        _scenario.AddNotebook("first", "First");
        var trashed = _scenario.AddNotebook("second", "Second");
        trashed.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle(NotebookListScope.Trash, page: 1, pageSize: 20);

        var item = Assert.Single(result.Value!.Items);
        Assert.Equal("second", item.Slug);
        Assert.Equal(1, result.Value.TotalCount);
    }

    [Fact]
    public async Task Pages_are_stable_and_report_the_whole_count()
    {
        _scenario.AddNotebook("first", "First");
        _scenario.AddNotebook("second", "Second");
        _scenario.AddNotebook("third", "Third");

        var firstPage = await Handle(NotebookListScope.Active, page: 1, pageSize: 2);
        var secondPage = await Handle(NotebookListScope.Active, page: 2, pageSize: 2);

        Assert.Equal(2, firstPage.Value!.Items.Count);
        Assert.Single(secondPage.Value!.Items);
        Assert.Equal(3, secondPage.Value.TotalCount);
        Assert.Equal(2, secondPage.Value.TotalPages);
        Assert.Empty(firstPage.Value.Items.Select(item => item.Id).Intersect(secondPage.Value.Items.Select(item => item.Id)));
    }

    [Fact]
    public async Task The_most_recently_updated_notebook_comes_first()
    {
        _scenario.AddNotebook("older", "Older", DateTimeOffset.UnixEpoch.AddDays(1));
        _scenario.AddNotebook("newer", "Newer", DateTimeOffset.UnixEpoch.AddDays(2));

        var result = await Handle(NotebookListScope.Active, page: 1, pageSize: 20);

        Assert.Equal(["newer", "older"], result.Value!.Items.Select(item => item.Slug));
    }

    [Fact]
    public async Task An_empty_page_is_returned_without_a_page_query()
    {
        var result = await Handle(NotebookListScope.Active, page: 2, pageSize: 20);

        Assert.True(result.IsSuccess);
        Assert.Empty(result.Value!.Items);
        Assert.Equal(0, result.Value.TotalCount);
        Assert.Equal(0, result.Value.TotalPages);
    }

    [Fact]
    public async Task A_caller_without_a_subject_is_unauthorized()
    {
        _scenario.CurrentUser.UserId = null;

        var result = await Handle(NotebookListScope.Active, page: 1, pageSize: 20);

        Assert.Equal(AuthErrors.InvalidToken, result.Error);
    }

    [Fact]
    public async Task Search_filters_by_title_or_description_and_sort_orders_by_title()
    {
        _scenario.AddNotebook("zebra", "Zebra", description: "Cooking notes");
        _scenario.AddNotebook("alpha", "Alpha", description: "Work");
        _scenario.AddNotebook("beta", "Beta", description: "Cooking guide");

        var result = await Handle(NotebookListScope.Active, page: 1, pageSize: 20, search: "  cooking ", sort: "title_asc");

        Assert.Equal(["beta", "zebra"], result.Value!.Items.Select(item => item.Slug));
        Assert.Equal(2, result.Value.TotalCount);
    }

    [Fact]
    public async Task An_invalid_sort_is_rejected()
    {
        var result = await Handle(NotebookListScope.Active, page: 1, pageSize: 20, sort: "unknown");

        Assert.Equal(NotebookErrors.InvalidSort, result.Error);
    }

    private Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(
        NotebookListScope scope,
        int page,
        int pageSize,
        string? search = null,
        string? sort = null
    ) =>
        new ListNotebooksQueryHandler(_scenario.CurrentUser, _scenario.Users, _scenario.Notebooks).Handle(
            new ListNotebooksQuery(scope, page, pageSize, search, sort),
            CancellationToken.None
        );
}
