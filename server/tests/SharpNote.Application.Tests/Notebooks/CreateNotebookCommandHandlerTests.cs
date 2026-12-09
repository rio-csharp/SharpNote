using SharpNote.Application.Auth;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.CreateNotebook;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class CreateNotebookCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task A_new_notebook_is_private_and_keeps_the_slug_it_was_given()
    {
        var result = await Handle("My First Notebook", slug: "my-first-notebook");

        Assert.True(result.IsSuccess);
        Assert.Equal("My First Notebook", result.Value!.Title);
        Assert.Equal("my-first-notebook", result.Value.Slug);
        Assert.Equal("private", result.Value.Visibility);
        Assert.Equal("tom", result.Value.OwnerUserName);
        Assert.Null(result.Value.Description);
        Assert.Single(_scenario.Notebooks.Notebooks);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Theory]
    [InlineData("  About notes  ", "About notes")]
    [InlineData("   ", null)]
    [InlineData(null, null)]
    public async Task Descriptions_are_trimmed_and_blank_ones_are_dropped(string? description, string? expected)
    {
        var result = await Handle("Notes", description);

        Assert.Equal(expected, result.Value!.Description);
    }

    [Fact]
    public async Task A_duplicate_slug_is_a_conflict()
    {
        var first = await Handle("Notes", slug: "notes");
        var second = await Handle("Notes again", slug: "notes");

        Assert.Equal("notes", first.Value!.Slug);
        Assert.Equal(NotebookErrors.SlugTaken, second.Error);
        Assert.Equal("Notes", first.Value.Title);
        Assert.Single(_scenario.Notebooks.Notebooks);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task The_slug_is_normalized_before_it_is_stored()
    {
        var result = await Handle("Notes", slug: "  Notes-2  ");

        Assert.Equal("notes-2", result.Value!.Slug);
    }

    [Fact]
    public async Task An_existing_slug_of_the_same_shape_is_a_conflict()
    {
        _scenario.AddNotebook("notes-2", "Notes 2");

        var result = await Handle("Notes 2", slug: "notes-2");

        Assert.Equal(NotebookErrors.SlugTaken, result.Error);
        Assert.Single(_scenario.Notebooks.Notebooks);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task A_slug_taken_by_another_owner_is_reused()
    {
        var other = _scenario.AddUser("sam");
        _scenario.AddNotebook("notes", ownerId: other.Id);

        var result = await Handle("Notes", slug: "notes");

        Assert.Equal("notes", result.Value!.Slug);
        Assert.Equal(2, _scenario.Notebooks.Notebooks.Count);
    }

    [Fact]
    public async Task A_slug_taken_between_the_check_and_the_insert_is_a_conflict()
    {
        _scenario.UnitOfWork.OnSave = () =>
            _scenario.Notebooks.Seed(Notebook.Create(_scenario.Owner.Id, "Notes", null, "notes", DateTimeOffset.UnixEpoch));
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException());

        var result = await Handle("Notes", slug: "notes");

        Assert.Equal(NotebookErrors.SlugTaken, result.Error);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
        Assert.Single(_scenario.Notebooks.Notebooks);
    }

    [Fact]
    public async Task A_caller_without_a_subject_is_unauthorized()
    {
        _scenario.CurrentUser.UserId = null;

        var result = await Handle("Notes");

        Assert.Equal(AuthErrors.InvalidToken, result.Error);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task An_unknown_owner_is_not_found()
    {
        _scenario.CurrentUser.UserId = Guid.CreateVersion7();

        var result = await Handle("Notes");

        Assert.Equal(AuthErrors.UserNotFound, result.Error);
    }

    [Fact]
    public async Task A_public_visibility_creates_a_public_notebook()
    {
        var result = await Handle("Notes", visibility: "public");

        Assert.True(result.IsSuccess);
        Assert.Equal("public", result.Value!.Visibility);
        Assert.Equal(Domain.Notebooks.NotebookVisibility.Public, _scenario.Notebooks.Notebooks.Single().Visibility);
    }

    [Fact]
    public async Task An_invalid_visibility_is_rejected()
    {
        var result = await Handle("Notes", visibility: "secret");

        Assert.Equal(NotebookErrors.InvalidVisibility, result.Error);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    private Task<Result<NotebookResponse>> Handle(
        string title,
        string? description = null,
        string slug = "notes",
        string? visibility = null
    ) =>
        new CreateNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.UnitOfWork,
            TimeProvider.System
        ).Handle(new CreateNotebookCommand(title, description, slug, visibility), CancellationToken.None);
}
