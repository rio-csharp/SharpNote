using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.UpdateNotebook;

namespace SharpNote.Application.Tests.Notebooks;

public class UpdateNotebookCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task Owner_updates_title_description_and_icon_without_changing_slug()
    {
        var notebook = _scenario.AddNotebook("my-slug", "Old Title");
        _scenario.Clock.Advance(TimeSpan.FromHours(1));

        var result = await Handle(notebook.Id, "New Title", "Updated desc", "📘");

        Assert.True(result.IsSuccess);
        Assert.Equal("New Title", result.Value!.Title);
        Assert.Equal("Updated desc", result.Value.Description);
        Assert.Equal("📘", result.Value.Icon);
        Assert.Equal("my-slug", result.Value.Slug);
        Assert.Equal(_scenario.Clock.Now, result.Value.UpdatedAtUtc);
    }

    [Fact]
    public async Task Duplicate_title_in_trash_is_rejected()
    {
        var trashed = _scenario.AddNotebook("trashed", "Reserved");
        trashed.MoveToTrash(_scenario.Clock.Now);
        var active = _scenario.AddNotebook("active", "Active");

        var result = await Handle(active.Id, "  reserved  ", null, null);

        Assert.Equal("notebook_title_taken", result.Error!.Code);
    }

    [Fact]
    public async Task Shared_recipient_cannot_update_notebook()
    {
        var notebook = _scenario.AddNotebook();
        var sam = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, sam);
        _scenario.CurrentUser.UserId = sam.Id;

        var result = await Handle(notebook.Id, "Hacked", null, null);

        Assert.Equal(NotebookErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task Concurrency_conflict_is_reported()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Handle(notebook.Id, "Updated", null, null);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    [Fact]
    public async Task Unknown_unique_constraint_violation_reports_concurrency_conflict()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(
            new InvalidOperationException(),
            "IX_Notebooks_SomeOtherConstraint"
        );

        var result = await Handle(notebook.Id, "Updated", null, null);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    [Fact]
    public async Task Title_unique_constraint_violation_reports_title_taken()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(
            new InvalidOperationException(),
            "IX_Notebooks_OwnerId_LowerTitle"
        );

        var result = await Handle(notebook.Id, "Updated", null, null);

        Assert.Equal(NotebookErrors.TitleTaken, result.Error);
    }

    private Task<Result<NotebookResponse>> Handle(Guid id, string title, string? description, string? icon) =>
        new UpdateNotebookCommandHandler(_scenario.AccessResolver, _scenario.Notebooks, _scenario.UnitOfWork, _scenario.Clock).Handle(
            new UpdateNotebookCommand(id, title, description, icon),
            CancellationToken.None
        );
}
