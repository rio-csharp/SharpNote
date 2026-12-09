using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ListPublicNotebooks;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class ListPublicNotebooksQueryHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task The_catalog_lists_only_public_untrashed_notebooks_whatever_the_owner()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "public-notes", "Public Notes");
        _scenario.AddNotebook("private-notes", "Private Notes");
        _scenario.AddNotebook(NotebookVisibility.Public, "trashed-notes", "Trashed Notes").MoveToTrash(DateTimeOffset.UnixEpoch);
        var other = _scenario.AddUser("sam");
        var samNotebook = Notebook.Create(other.Id, "Sam Notes", null, "sam-notes", DateTimeOffset.UnixEpoch);
        samNotebook.ChangeVisibility(NotebookVisibility.Public, DateTimeOffset.UnixEpoch);
        _scenario.Notebooks.Seed(samNotebook);

        var result = await Handle(page: 1, pageSize: 20);

        Assert.True(result.IsSuccess);
        Assert.Equal(["public-notes", "sam-notes"], result.Value!.Items.Select(item => item.Slug).Order());
        Assert.Equal(2, result.Value.TotalCount);
        Assert.Equal("tom", result.Value.Items.Single(item => item.Slug == "public-notes").OwnerUserName);
        Assert.Equal("sam", result.Value.Items.Single(item => item.Slug == "sam-notes").OwnerUserName);
    }

    [Fact]
    public async Task The_catalog_is_paginated()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "first", "First");
        _scenario.AddNotebook(NotebookVisibility.Public, "second", "Second");
        _scenario.AddNotebook(NotebookVisibility.Public, "third", "Third");

        var firstPage = await Handle(page: 1, pageSize: 2);
        var secondPage = await Handle(page: 2, pageSize: 2);

        Assert.Equal(2, firstPage.Value!.Items.Count);
        Assert.Single(secondPage.Value!.Items);
        Assert.Equal(3, secondPage.Value.TotalCount);
        Assert.Equal(2, secondPage.Value.TotalPages);
    }

    [Fact]
    public async Task The_most_recently_updated_public_notebook_comes_first()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "older", "Older", DateTimeOffset.UnixEpoch.AddDays(1));
        _scenario.AddNotebook(NotebookVisibility.Public, "newer", "Newer", DateTimeOffset.UnixEpoch.AddDays(2));

        var result = await Handle(page: 1, pageSize: 20);

        Assert.Equal(["newer", "older"], result.Value!.Items.Select(item => item.Slug));
    }

    [Fact]
    public async Task Public_listing_supports_search_and_title_sort()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "zeta", "Zeta Notes");
        _scenario.AddNotebook(NotebookVisibility.Public, "alpha", "Alpha Notes");
        _scenario.AddNotebook(NotebookVisibility.Public, "other", "Other");

        var result = await Handle(page: 1, pageSize: 20, search: "notes", sort: "title_asc");

        Assert.Equal(["alpha", "zeta"], result.Value!.Items.Select(item => item.Slug));
        Assert.Equal(2, result.Value.TotalCount);
    }

    private Task<Result<PagedResponse<NotebookSummaryResponse>>> Handle(
        int page,
        int pageSize,
        string? search = null,
        string? sort = null
    ) =>
        new ListPublicNotebooksQueryHandler(_scenario.Notebooks).Handle(
            new ListPublicNotebooksQuery(page, pageSize, search, sort),
            CancellationToken.None
        );
}
