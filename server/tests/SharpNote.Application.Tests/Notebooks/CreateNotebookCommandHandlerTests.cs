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
    public async Task A_new_notebook_always_starts_private_and_supports_title_only_creation()
    {
        var result = await Handle("English Learning");

        Assert.True(result.IsSuccess);
        Assert.Equal("English Learning", result.Value!.Title);
        Assert.Equal("english-learning", result.Value.Slug);
        Assert.Equal("private", result.Value.Visibility);
        Assert.Equal("tom", result.Value.OwnerUserName);
        Assert.Null(result.Value.Description);
        Assert.Null(result.Value.Icon);
        Assert.Single(_scenario.Notebooks.Notebooks);
    }

    [Fact]
    public async Task A_non_latin_title_gets_a_usable_generated_slug()
    {
        var result = await Handle("英语学习", icon: "📘");

        Assert.True(result.IsSuccess);
        Assert.True(NotebookSlug.IsValid(result.Value!.Slug));
        Assert.Equal("📘", result.Value.Icon);
        Assert.Equal("private", result.Value.Visibility);
    }

    [Fact]
    public async Task Duplicate_title_is_rejected_case_insensitively_even_in_trash()
    {
        var created = _scenario.AddNotebook("english", "English");
        created.MoveToTrash(DateTimeOffset.UnixEpoch);

        var result = await Handle("  english  ");

        Assert.Equal(NotebookErrors.TitleTakenInTrash.Code, result.Error!.Code);
        Assert.Equal("notebook_title_taken", result.Error.Code);
    }

    [Fact]
    public async Task Another_owner_can_reuse_the_same_title_and_slug()
    {
        var other = _scenario.AddUser("sam");
        _scenario.AddNotebook("notes", "Notes", ownerId: other.Id);

        var result = await Handle("Notes", slug: "notes");

        Assert.True(result.IsSuccess);
        Assert.Equal("notes", result.Value!.Slug);
        Assert.Equal(2, _scenario.Notebooks.Notebooks.Count);
    }

    [Fact]
    public async Task Custom_slug_conflict_is_rejected_without_rewriting()
    {
        _scenario.AddNotebook("notes", "First");

        var result = await Handle("Second", slug: "notes");

        Assert.Equal(NotebookErrors.SlugTaken, result.Error);
    }

    [Fact]
    public async Task Generated_slug_collision_retries_with_a_random_suffix()
    {
        _scenario.AddNotebook("notes", "Original");

        var result = await Handle("Notes Two", slug: null);
        Assert.True(result.IsSuccess);

        _scenario.AddNotebook("second", "Second");
        var collided = await Handle("Second!", slug: null);
        Assert.True(collided.IsSuccess);
        Assert.StartsWith("second-", collided.Value!.Slug, StringComparison.Ordinal);
        Assert.NotEqual("second", collided.Value.Slug);
    }

    [Fact]
    public async Task Title_constraint_violation_during_save_is_reported_as_title_taken()
    {
        _scenario.UnitOfWork.OnSave = () =>
            _scenario.Notebooks.Seed(Notebook.Create(_scenario.Owner.Id, "Notes", null, null, "other", DateTimeOffset.UnixEpoch));
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(
            new InvalidOperationException(),
            "IX_Notebooks_OwnerId_LowerTitle"
        );

        var result = await Handle("Notes", slug: "notes");

        Assert.Equal("notebook_title_taken", result.Error!.Code);
    }

    [Fact]
    public async Task A_caller_without_a_subject_is_unauthorized()
    {
        _scenario.CurrentUser.UserId = null;

        var result = await Handle("Notes");

        Assert.Equal(AuthErrors.InvalidToken, result.Error);
    }

    private Task<Result<NotebookResponse>> Handle(string title, string? description = null, string? icon = null, string? slug = null) =>
        new CreateNotebookCommandHandler(
            _scenario.CurrentUserService,
            _scenario.Notebooks,
            _scenario.UnitOfWork,
            TimeProvider.System
        ).Handle(new CreateNotebookCommand(title, description, icon, slug), CancellationToken.None);
}
