using SharpNote.Application.Auth;
using SharpNote.Application.Common;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.DisableNotebookAccessCode;
using SharpNote.Application.Notebooks.GetNotebookByUrl;
using SharpNote.Application.Notebooks.IssueNotebookAccessCode;
using SharpNote.Application.Notebooks.RestoreNotebook;
using SharpNote.Application.Notebooks.TrashNotebook;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class GetNotebookByUrlQueryHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task A_public_notebook_is_read_anonymously()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "my-notes", "My Notes");
        _scenario.CurrentUser.UserId = null;

        var result = await Handle("tom", "my-notes");

        Assert.True(result.IsSuccess);
        Assert.Equal(notebook.Id, result.Value!.Id);
        Assert.Equal("tom", result.Value.OwnerUserName);
        Assert.Equal(NotebookAccessNames.Public, result.Value.Access);
        Assert.Null(result.Value.Role);
    }

    [Fact]
    public async Task A_private_notebook_is_not_found_anonymously()
    {
        _scenario.AddNotebook("my-notes");
        _scenario.CurrentUser.UserId = null;

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes")).Error);
    }

    [Fact]
    public async Task A_private_notebook_and_a_missing_notebook_answer_the_same_error()
    {
        _scenario.AddNotebook("my-notes");
        _scenario.CurrentUser.UserId = null;

        var privateNotebook = await Handle("tom", "my-notes");
        var missingNotebook = await Handle("tom", "no-such-notebook");
        var missingOwner = await Handle("nobody", "my-notes");

        Assert.Equal(NotebookErrors.NotFound, privateNotebook.Error);
        Assert.Equal(privateNotebook.Error, missingNotebook.Error);
        Assert.Equal(privateNotebook.Error, missingOwner.Error);
    }

    [Theory]
    [InlineData(NotebookVisibility.Private)]
    [InlineData(NotebookVisibility.Public)]
    public async Task The_owner_reads_with_owner_access_regardless_of_visibility(NotebookVisibility visibility)
    {
        _scenario.AddNotebook(visibility, "my-notes");

        var result = await Handle("tom", "my-notes");

        Assert.True(result.IsSuccess);
        Assert.Equal(NotebookAccessNames.Owner, result.Value!.Access);
        Assert.Equal(NotebookRoleNames.Manage, result.Value.Role);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(FakeAccessSecretService.DefaultCode)]
    public async Task A_shared_account_reads_a_private_notebook_with_shared_access(string? code)
    {
        var notebook = _scenario.AddNotebook("my-notes");
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader);
        _scenario.AddAccessCode(notebook);
        _scenario.CurrentUser.UserId = reader.Id;

        var result = await Handle("tom", "my-notes", code);

        Assert.True(result.IsSuccess);
        Assert.Equal(NotebookAccessNames.Shared, result.Value!.Access);
        Assert.Equal(NotebookRoleNames.Read, result.Value.Role);
    }

    [Fact]
    public async Task An_account_without_a_share_cannot_read_a_private_notebook()
    {
        _scenario.AddNotebook("my-notes");
        var stranger = _scenario.AddUser("sam");
        _scenario.CurrentUser.UserId = stranger.Id;

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes")).Error);
    }

    [Fact]
    public async Task A_code_holder_reads_a_private_notebook()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);
        _scenario.CurrentUser.UserId = null;

        var result = await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode);

        Assert.True(result.IsSuccess);
        Assert.Equal(NotebookAccessNames.AccessCode, result.Value!.Access);
        Assert.Null(result.Value.Role);
    }

    [Fact]
    public async Task A_code_opens_only_the_notebook_it_belongs_to()
    {
        var shared = _scenario.AddNotebook("my-notes");
        var other = _scenario.AddNotebook("other-notes");
        _scenario.AddAccessCode(shared);
        _scenario.AddAccessCode(other, "ZYXW-VTSR-QPNM-KJHG");
        _scenario.CurrentUser.UserId = null;

        Assert.True((await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).IsSuccess);
        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "other-notes", FakeAccessSecretService.DefaultCode)).Error);
        Assert.True((await Handle("tom", "other-notes", "ZYXW-VTSR-QPNM-KJHG")).IsSuccess);
    }

    [Fact]
    public async Task A_rotated_code_stops_opening_the_notebook()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);
        _scenario.CurrentUser.UserId = null;

        _scenario.CurrentUser.UserId = _scenario.Owner.Id;
        _scenario.Secrets.NextCode = "ZYXW-VTSR-QPNM-KJHG";
        Assert.True((await Issue(notebook.Id)).IsSuccess);
        _scenario.CurrentUser.UserId = null;

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
        Assert.True((await Handle("tom", "my-notes", "ZYXW-VTSR-QPNM-KJHG")).IsSuccess);
    }

    [Fact]
    public async Task A_disabled_code_does_not_open_the_notebook()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);

        var disabled = await new DisableNotebookAccessCodeCommandHandler(
            _scenario.AccessResolver,
            _scenario.Access,
            _scenario.UnitOfWork
        ).Handle(new DisableNotebookAccessCodeCommand(notebook.Id), CancellationToken.None);

        _scenario.CurrentUser.UserId = null;

        Assert.True(disabled.IsSuccess);
        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
    }

    [Fact]
    public async Task A_code_does_not_open_a_trashed_notebook()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);
        _scenario.CurrentUser.UserId = null;
        notebook.MoveToTrash(_scenario.Clock.Now);

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
    }

    [Fact]
    public async Task A_revoked_share_does_not_return_after_restore()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader);
        _scenario.CurrentUser.UserId = reader.Id;

        Assert.Equal(NotebookAccessNames.Shared, (await Handle("tom", "my-notes")).Value!.Access);

        _scenario.CurrentUser.UserId = _scenario.Owner.Id;
        Assert.True((await Trash(notebook.Id)).IsSuccess);
        Assert.True((await Restore(notebook.Id)).IsSuccess);
        _scenario.CurrentUser.UserId = reader.Id;
        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes")).Error);
    }

    [Fact]
    public async Task A_revoked_access_code_does_not_return_after_restore()
    {
        var notebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(notebook);
        _scenario.CurrentUser.UserId = null;

        Assert.Equal(NotebookAccessNames.AccessCode, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Value!.Access);

        _scenario.CurrentUser.UserId = _scenario.Owner.Id;
        Assert.True((await Trash(notebook.Id)).IsSuccess);
        Assert.True((await Restore(notebook.Id)).IsSuccess);
        _scenario.CurrentUser.UserId = null;
        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", FakeAccessSecretService.DefaultCode)).Error);
    }

    [Fact]
    public async Task An_old_slug_is_not_found()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "old-slug");
        notebook.ChangeSlug("new-slug", DateTimeOffset.UnixEpoch);

        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "old-slug")).Error);
        Assert.True((await Handle("tom", "new-slug")).IsSuccess);
    }

    [Fact]
    public async Task The_lookup_ignores_the_case_and_padding_of_both_segments()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "my-notes");

        Assert.True((await Handle("  TOM  ", "My-Notes")).IsSuccess);
    }

    [Fact]
    public async Task An_unknown_code_is_ignored_for_a_public_notebook_and_refused_for_a_private_one()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "public-notes");
        var privateNotebook = _scenario.AddNotebook("my-notes");
        _scenario.AddAccessCode(privateNotebook);
        _scenario.CurrentUser.UserId = null;

        Assert.True((await Handle("tom", "public-notes", "ZZZZ-ZZZZ-ZZZZ-ZZZZ")).IsSuccess);
        Assert.Equal(NotebookErrors.NotFound, (await Handle("tom", "my-notes", "ZZZZ-ZZZZ-ZZZZ-ZZZZ")).Error);
    }

    [Fact]
    public async Task A_shared_account_reads_a_public_notebook_with_shared_access_kind()
    {
        var notebook = _scenario.AddNotebook(NotebookVisibility.Public, "public-notes");
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader, NotebookRole.Write);
        _scenario.CurrentUser.UserId = reader.Id;

        var result = await Handle("tom", "public-notes");

        Assert.True(result.IsSuccess);
        Assert.Equal(NotebookAccessNames.Shared, result.Value!.Access);
        Assert.Equal(NotebookRoleNames.Write, result.Value.Role);
    }

    [Fact]
    public async Task A_deleted_authenticated_user_cannot_read_by_url()
    {
        _scenario.AddNotebook(NotebookVisibility.Public, "public-notes");
        _scenario.CurrentUser.UserId = Guid.CreateVersion7();

        var result = await Handle("tom", "public-notes");

        Assert.Equal(AuthErrors.UserNotFound, result.Error);
    }

    private Task<Result<NotebookReadResponse>> Handle(string userName, string slug, string? code = null) =>
        new GetNotebookByUrlQueryHandler(
            _scenario.CurrentUserService,
            _scenario.Users,
            _scenario.Notebooks,
            _scenario.ReadAccessEvaluator
        ).Handle(new GetNotebookByUrlQuery(userName, slug, code), CancellationToken.None);

    private Task<Result> Trash(Guid notebookId) =>
        new TrashNotebookCommandHandler(
            _scenario.AccessResolver,
            _scenario.Shares,
            _scenario.Access,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new TrashNotebookCommand(notebookId), CancellationToken.None);

    private Task<Result<NotebookResponse>> Restore(Guid notebookId) =>
        new RestoreNotebookCommandHandler(_scenario.AccessResolver, _scenario.UnitOfWork, _scenario.Clock).Handle(
            new RestoreNotebookCommand(notebookId),
            CancellationToken.None
        );

    private Task<Result<NotebookAccessCodeResponse>> Issue(Guid notebookId) =>
        new IssueNotebookAccessCodeCommandHandler(
            _scenario.AccessResolver,
            _scenario.Access,
            _scenario.Secrets,
            _scenario.Secrets,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new IssueNotebookAccessCodeCommand(notebookId), CancellationToken.None);
}
