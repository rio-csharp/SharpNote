using Microsoft.Extensions.Logging.Abstractions;
using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.DisableNotebookAccessCode;
using SharpNote.Application.Notebooks.GetNotebookAccessCode;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class NotebookAccessCodeCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task The_owner_issues_a_code_and_stores_it()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Issue(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(FakeAccessSecretService.DefaultCode, result.Value!.Code);
        Assert.Equal(_scenario.Clock.Now, result.Value.IssuedAtUtc);

        var stored = await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.True(_scenario.Secrets.TryUnprotect(notebook.Id, stored.ProtectedCode, out var decoded));
        Assert.Equal(FakeAccessSecretService.DefaultCode, decoded.Reveal());
    }

    [Fact]
    public async Task A_public_notebook_cannot_issue_an_access_code()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public);

        var result = await Issue(notebook.Id);

        Assert.Equal(NotebookErrors.PublicAccessCodeNotAllowed, result.Error);
        Assert.Null(await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Rotating_replaces_the_code_in_place()
    {
        var notebook = _scenario.AddNotebook();
        await Issue(notebook.Id);
        var before = await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None);
        var beforeProtected = before!.ProtectedCode;

        _scenario.Secrets.NextCode = "ZYXW-VTSR-QPNM-KJHG";
        var rotated = await Issue(notebook.Id);
        var after = await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None);

        Assert.Equal("ZYXW-VTSR-QPNM-KJHG", rotated.Value!.Code);
        Assert.Equal(notebook.Id, after!.NotebookId);
        Assert.NotEqual(beforeProtected, after.ProtectedCode);
        Assert.True(_scenario.Secrets.TryUnprotect(notebook.Id, after.ProtectedCode, out var decoded));
        Assert.Equal("ZYXW-VTSR-QPNM-KJHG", decoded.Reveal());
        Assert.Equal(_scenario.Clock.Now, after.UpdatedAtUtc);
    }

    [Fact]
    public async Task A_rotation_that_loses_a_race_is_a_conflict_instead_of_a_dead_code()
    {
        var notebook = _scenario.AddNotebook();
        await Issue(notebook.Id);
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        var result = await Issue(notebook.Id);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    [Fact]
    public async Task A_first_code_that_loses_the_insert_race_is_a_conflict()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException());

        var result = await Issue(notebook.Id);

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
    }

    [Fact]
    public async Task Only_the_owner_can_issue_a_code()
    {
        var notebook = _scenario.AddNotebook();
        var stranger = _scenario.AddUser("sam");
        _scenario.CurrentUser.UserId = stranger.Id;

        Assert.Equal(NotebookErrors.NotFound, (await Issue(notebook.Id)).Error);
        Assert.Null(await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None));
    }

    [Fact]
    public async Task A_trashed_notebook_cannot_get_a_code()
    {
        var notebook = _scenario.AddNotebook();
        notebook.MoveToTrash(_scenario.Clock.Now);

        Assert.Equal(NotebookErrors.InTrash, (await Issue(notebook.Id)).Error);
    }

    [Fact]
    public async Task Disabling_removes_the_code()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddAccessCode(notebook);

        var result = await Disable(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.Null(await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Disabling_a_notebook_without_a_code_is_idempotent()
    {
        var notebook = _scenario.AddNotebook();

        Assert.True((await Disable(notebook.Id)).IsSuccess);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Only_the_owner_can_disable_a_code()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddAccessCode(notebook);
        var stranger = _scenario.AddUser("sam");
        _scenario.CurrentUser.UserId = stranger.Id;

        Assert.Equal(NotebookErrors.NotFound, (await Disable(notebook.Id)).Error);
        Assert.NotNull(await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None));
    }

    [Fact]
    public async Task The_status_returns_the_code_when_issued_for_a_private_notebook()
    {
        var notebook = _scenario.AddNotebook();

        var missing = await Status(notebook.Id);

        Assert.False(missing.Value!.IsEnabled);
        Assert.Null(missing.Value.Code);
        Assert.Null(missing.Value.CreatedAtUtc);

        var code = _scenario.AddAccessCode(notebook);

        var enabled = await Status(notebook.Id);

        Assert.True(enabled.Value!.IsEnabled);
        Assert.Equal(FakeAccessSecretService.DefaultCode, enabled.Value.Code);
        Assert.Equal(code.CreatedAtUtc, enabled.Value.CreatedAtUtc);
        Assert.Equal(code.UpdatedAtUtc, enabled.Value.UpdatedAtUtc);
    }

    [Fact]
    public async Task An_unreadable_stored_code_is_reported_as_enabled_with_null_code_and_preserved()
    {
        var notebook = _scenario.AddNotebook();
        var corrupted = NotebookAccessCode.Issue(notebook.Id, "v1:unknown:corrupted", _scenario.Clock.Now);
        _scenario.Access.Seed(corrupted);

        var status = await Status(notebook.Id);

        Assert.True(status.IsSuccess);
        Assert.True(status.Value!.IsEnabled);
        Assert.Null(status.Value.Code);
        Assert.Equal(corrupted.CreatedAtUtc, status.Value.CreatedAtUtc);
        Assert.NotNull(await _scenario.Access.FindAccessCodeAsync(notebook.Id, CancellationToken.None));
    }

    [Fact]
    public async Task The_status_follows_the_live_code_after_a_rotation()
    {
        var notebook = _scenario.AddNotebook();
        await Issue(notebook.Id);
        var firstCreated = _scenario.Clock.Now;

        _scenario.Clock.Advance(TimeSpan.FromMinutes(10));
        _scenario.Secrets.NextCode = "ZYXW-VTSR-QPNM-KJHG";
        await Issue(notebook.Id);

        var status = await Status(notebook.Id);

        Assert.True(status.Value!.IsEnabled);
        Assert.Equal("ZYXW-VTSR-QPNM-KJHG", status.Value.Code);
        Assert.Equal(firstCreated, status.Value.CreatedAtUtc);
        Assert.Equal(_scenario.Clock.Now, status.Value.UpdatedAtUtc);
    }

    private Task<Result<NotebookAccessCodeResponse>> Issue(Guid notebookId) =>
        new IssueNotebookAccessCodeCommandHandler(
            _scenario.AccessResolver,
            _scenario.Access,
            _scenario.Secrets,
            _scenario.Secrets,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new IssueNotebookAccessCodeCommand(notebookId), CancellationToken.None);

    private Task<Result> Disable(Guid notebookId) =>
        new DisableNotebookAccessCodeCommandHandler(_scenario.AccessResolver, _scenario.Access, _scenario.UnitOfWork).Handle(
            new DisableNotebookAccessCodeCommand(notebookId),
            CancellationToken.None
        );

    private Task<Result<NotebookAccessCodeStatusResponse>> Status(Guid notebookId) =>
        new GetNotebookAccessCodeQueryHandler(
            _scenario.AccessResolver,
            _scenario.Access,
            _scenario.Secrets,
            NullLogger<GetNotebookAccessCodeQueryHandler>.Instance
        ).Handle(new GetNotebookAccessCodeQuery(notebookId), CancellationToken.None);
}
