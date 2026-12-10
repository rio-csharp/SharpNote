using SharpNote.Application.Auth;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Pages.Shared;
using SharpNote.Application.Search;
using SharpNote.Application.Search.Abstractions;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Application.Tests.Notebooks;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Tests.Search;

public sealed class SearchNotesQueryTests
{
    private readonly SearchNotesQueryValidator _validator = new();

    private static (NotebookScenario Scenario, PageAccessResolver Access) CreateScenario()
    {
        var scenario = new NotebookScenario();
        var pages = new FakePageRepository();
        var access = new PageAccessResolver(
            scenario.CurrentUserService,
            scenario.Notebooks,
            scenario.Notebooks,
            scenario.AccessResolver,
            scenario.ReadAccessEvaluator,
            pages,
            pages
        );
        return (scenario, access);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Validator_rejects_blank_query(string query) => Assert.False(_validator.Validate(new SearchNotesQuery(query)).IsValid);

    [Fact]
    public void Validator_rejects_nul_in_search_query()
    {
        var result = _validator.Validate(new SearchNotesQuery("sharp\0note"));

        Assert.Equal(nameof(SearchNotesQuery.Query), Assert.Single(result.Errors).PropertyName);
    }

    [Fact]
    public void Validator_rejects_overlong_query_and_invalid_limit()
    {
        Assert.False(_validator.Validate(new SearchNotesQuery(new string('a', SearchNotesQuery.MaxQueryLength + 1))).IsValid);
        Assert.False(_validator.Validate(new SearchNotesQuery("hello", Limit: 0)).IsValid);
        Assert.False(_validator.Validate(new SearchNotesQuery("hello", Limit: SearchNotesQuery.MaxLimit + 1)).IsValid);
        Assert.True(_validator.Validate(new SearchNotesQuery("hello", Limit: 20)).IsValid);
    }

    [Fact]
    public void Snippet_centers_around_match_and_collapses_whitespace()
    {
        var prefix = new string('a', 90);
        var suffix = new string('b', 90);
        var text = $"{prefix}   sharp\n\tnote   {suffix}";

        var snippet = SearchSnippet.Build(text, "sharp note", maxLength: 60);

        Assert.Contains("sharp note", snippet);
        Assert.StartsWith("…", snippet);
        Assert.EndsWith("…", snippet);
        Assert.True(snippet.Length <= 62);
    }

    [Fact]
    public async Task Global_search_requires_authentication()
    {
        var (scenario, access) = CreateScenario();
        scenario.CurrentUser.UserId = null;
        var store = new FakeSearchReadStore();
        var handler = new SearchNotesQueryHandler(scenario.CurrentUserService, access, store);

        var result = await handler.Handle(new SearchNotesQuery("architecture"), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(AuthErrors.InvalidToken, result.Error);
    }

    [Fact]
    public async Task Notebook_search_allows_public_notebook_anonymously_and_returns_snippets()
    {
        var (scenario, access) = CreateScenario();
        scenario.CurrentUser.UserId = null;
        var notebook = scenario.AddNotebook("public-docs", "Public Docs");
        notebook.ChangeVisibility(NotebookVisibility.Public, scenario.Clock.GetUtcNow());
        var store = new FakeSearchReadStore
        {
            Hits =
            [
                new SearchHitData(
                    notebook.Id,
                    notebook.Title,
                    notebook.Slug,
                    scenario.Owner.UserName,
                    Guid.NewGuid(),
                    "intro",
                    "Introduction",
                    PageKind.Document,
                    false,
                    Guid.NewGuid(),
                    "paragraph",
                    "SharpNote supports full-text search across blocks.",
                    scenario.Clock.GetUtcNow()
                ),
            ],
        };
        var handler = new SearchNotesQueryHandler(scenario.CurrentUserService, access, store);

        var result = await handler.Handle(new SearchNotesQuery("  full-text  ", notebook.Id), CancellationToken.None);

        Assert.True(result.IsSuccess);
        var hit = Assert.Single(result.Value!.Items);
        Assert.Equal("full-text", store.LastQuery);
        Assert.Equal("document", hit.PageKind);
        Assert.Contains("full-text", hit.Snippet);
    }

    [Fact]
    public async Task Notebook_search_hides_private_notebook_from_unauthorized_caller()
    {
        var (scenario, access) = CreateScenario();
        scenario.CurrentUser.UserId = null;
        var notebook = scenario.AddNotebook("private-notes", "Private Notes");
        var store = new FakeSearchReadStore();
        var handler = new SearchNotesQueryHandler(scenario.CurrentUserService, access, store);

        var result = await handler.Handle(new SearchNotesQuery("secret", notebook.Id), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    private sealed class FakeSearchReadStore : ISearchReadStore
    {
        public List<SearchHitData> Hits { get; init; } = [];
        public string? LastQuery { get; private set; }

        public Task<IReadOnlyList<SearchHitData>> SearchNotebookAsync(
            Guid notebookId,
            string query,
            bool includeArchived,
            int limit,
            CancellationToken cancellationToken
        )
        {
            LastQuery = query;
            return Task.FromResult<IReadOnlyList<SearchHitData>>(Hits);
        }

        public Task<IReadOnlyList<SearchHitData>> SearchAccessibleAsync(
            Guid userId,
            string query,
            bool includeArchived,
            int limit,
            CancellationToken cancellationToken
        )
        {
            LastQuery = query;
            return Task.FromResult<IReadOnlyList<SearchHitData>>(Hits);
        }
    }
}
