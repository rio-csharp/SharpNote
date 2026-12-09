using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ChangeNotebookVisibility;
using SharpNote.Application.Notebooks.DeleteNotebook;
using SharpNote.Application.Notebooks.GetNotebook;
using SharpNote.Application.Notebooks.RenameNotebook;
using SharpNote.Application.Notebooks.RestoreNotebook;
using SharpNote.Application.Notebooks.ShareNotebook;
using SharpNote.Application.Notebooks.TrashNotebook;
using SharpNote.Application.Notebooks.UpdateNotebook;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class NotebookRoleTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task A_reader_sees_the_notebook_but_cannot_change_it()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader, NotebookRole.Read);
        _scenario.CurrentUser.UserId = reader.Id;

        Assert.True((await Get(notebook.Id)).IsSuccess);
        Assert.Equal(NotebookErrors.NotFound, (await Rename(notebook.Id, "renamed")).Error);
        Assert.Equal(NotebookErrors.NotFound, (await Update(notebook.Id, "Title", null)).Error);
    }

    [Fact]
    public async Task A_writer_changes_metadata_but_not_the_slug_or_visibility()
    {
        var notebook = _scenario.AddNotebook();
        var writer = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, writer, NotebookRole.Write);
        _scenario.CurrentUser.UserId = writer.Id;

        Assert.True((await Update(notebook.Id, "New title", "New description")).IsSuccess);
        Assert.Equal(NotebookErrors.NotFound, (await Rename(notebook.Id, "renamed")).Error);
        Assert.Equal("notes", notebook.Slug);
        Assert.Equal(NotebookErrors.NotFound, (await ChangeVisibility(notebook.Id, NotebookVisibilityNames.Public)).Error);
    }

    [Fact]
    public async Task A_manager_renames_the_slug_changes_visibility_and_shares_the_notebook()
    {
        var notebook = _scenario.AddNotebook();
        var manager = _scenario.AddUser("sam");
        var reader = _scenario.AddUser("kim");
        _scenario.AddShare(notebook, manager, NotebookRole.Manage);
        _scenario.CurrentUser.UserId = manager.Id;

        Assert.True((await Rename(notebook.Id, "renamed")).IsSuccess);
        Assert.True((await ChangeVisibility(notebook.Id, NotebookVisibilityNames.Public)).IsSuccess);
        Assert.True((await ShareWith(notebook.Id, reader.UserName, NotebookRoleNames.Write)).IsSuccess);
    }

    [Fact]
    public async Task A_manager_cannot_trash_restore_or_delete_another_owners_notebook()
    {
        var notebook = _scenario.AddNotebook();
        var manager = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, manager, NotebookRole.Manage);
        _scenario.CurrentUser.UserId = manager.Id;

        Assert.Equal(NotebookErrors.NotFound, (await Trash(notebook.Id)).Error);
        Assert.False(notebook.IsTrashed);

        notebook.MoveToTrash(DateTimeOffset.UnixEpoch);
        Assert.Equal(NotebookErrors.NotFound, (await Restore(notebook.Id)).Error);
        Assert.Equal(NotebookErrors.NotFound, (await Delete(notebook.Id)).Error);
    }

    [Fact]
    public async Task A_stranger_is_answered_not_found_rather_than_forbidden()
    {
        var notebook = _scenario.AddNotebook();
        var stranger = _scenario.AddUser("sam");
        _scenario.CurrentUser.UserId = stranger.Id;

        Assert.Equal(NotebookErrors.NotFound, (await Get(notebook.Id)).Error);
        Assert.Equal(NotebookErrors.NotFound, (await Rename(notebook.Id, "renamed")).Error);
    }

    [Fact]
    public async Task Re_sharing_raises_the_role_and_keeps_the_grant_time()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        var share = _scenario.AddShare(notebook, reader, NotebookRole.Read, DateTimeOffset.UnixEpoch);

        var result = await ShareWith(notebook.Id, reader.UserName, NotebookRoleNames.Write);

        Assert.True(result.IsSuccess);
        Assert.Equal(NotebookRoleNames.Write, result.Value!.Role);
        Assert.Equal(share.GrantedAtUtc, result.Value.GrantedAtUtc);
        Assert.Equal(NotebookRole.Write, share.Role);
    }

    [Fact]
    public async Task Re_sharing_with_the_same_role_writes_nothing()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader, NotebookRole.Read);

        var before = _scenario.UnitOfWork.SaveChangesCount;
        var result = await ShareWith(notebook.Id, reader.UserName, NotebookRoleNames.Read);

        Assert.True(result.IsSuccess);
        Assert.Equal(before, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task An_unknown_role_is_rejected()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddUser("sam");

        Assert.Equal(NotebookErrors.InvalidRole, (await ShareWith(notebook.Id, "sam", "owner")).Error);
    }

    private Task<Result<NotebookResponse>> Get(Guid notebookId) =>
        new GetNotebookQueryHandler(_scenario.CurrentUser, _scenario.Users, _scenario.Notebooks).Handle(
            new GetNotebookQuery(notebookId),
            CancellationToken.None
        );

    private Task<Result<NotebookResponse>> Rename(Guid notebookId, string slug) =>
        new RenameNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new RenameNotebookCommand(notebookId, slug), CancellationToken.None);

    private Task<Result<NotebookResponse>> Update(Guid notebookId, string title, string? description) =>
        new UpdateNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new UpdateNotebookCommand(notebookId, title, description), CancellationToken.None);

    private Task<Result<NotebookResponse>> ChangeVisibility(Guid notebookId, string visibility) =>
        new ChangeNotebookVisibilityCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.Access,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new ChangeNotebookVisibilityCommand(notebookId, visibility), CancellationToken.None);

    private Task<Result<NotebookShareResponse>> ShareWith(Guid notebookId, string userName, string role) =>
        new ShareNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.Shares,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new ShareNotebookCommand(notebookId, userName, role), CancellationToken.None);

    private Task<Result> Trash(Guid notebookId) =>
        new TrashNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.Shares,
            _scenario.Access,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new TrashNotebookCommand(notebookId), CancellationToken.None);

    private Task<Result<NotebookResponse>> Restore(Guid notebookId) =>
        new RestoreNotebookCommandHandler(
            _scenario.CurrentUser,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new RestoreNotebookCommand(notebookId), CancellationToken.None);

    private Task<Result> Delete(Guid notebookId) =>
        new DeleteNotebookCommandHandler(_scenario.CurrentUser, _scenario.Users, _scenario.Notebooks, _scenario.UnitOfWork).Handle(
            new DeleteNotebookCommand(notebookId),
            CancellationToken.None
        );
}
