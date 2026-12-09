using SharpNote.Application.Common;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.ListNotebookShares;
using SharpNote.Application.Notebooks.ListSharedNotebooks;
using SharpNote.Application.Notebooks.RevokeNotebookShare;
using SharpNote.Application.Notebooks.ShareNotebook;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

public class NotebookShareCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task Sharing_with_an_existing_username_leaves_an_invitation_pending()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");

        var result = await Share(notebook.Id, "sam");

        Assert.True(result.IsSuccess);
        Assert.Equal(notebook.Id, result.Value!.NotebookId);
        Assert.Equal("sam", result.Value.Recipient);
        Assert.Equal(_scenario.Clock.Now, result.Value.GrantedAtUtc);
        Assert.True(result.Value.IsPending);
        Assert.False(await _scenario.Shares.IsSharedWithAsync(notebook.Id, reader.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Sharing_with_an_existing_email_leaves_an_invitation_pending()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");

        var result = await Share(notebook.Id, "  SAM@Example.COM ");

        Assert.True(result.IsSuccess);
        Assert.Equal("sam@example.com", result.Value!.Recipient);
        Assert.True(result.Value.IsPending);
        Assert.False(await _scenario.Shares.IsSharedWithAsync(notebook.Id, reader.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Sharing_twice_keeps_the_first_grant()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddUser("sam");

        var first = await Share(notebook.Id, "sam");
        _scenario.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = await Share(notebook.Id, "sam");

        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value!.GrantedAtUtc, second.Value!.GrantedAtUtc);
        Assert.Single(_scenario.Shares.Shares);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task A_racing_grant_of_the_same_account_keeps_the_first_grant()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        var firstGrant = DateTimeOffset.UnixEpoch;

        // The hook runs after this save is decided, so the racing grant lands after the handler's own lookup.
        _scenario.UnitOfWork.OnSave = () => _scenario.Shares.Seed(
            NotebookShare.Create(notebook.Id, reader.UserName, reader.Id, NotebookRole.Read, firstGrant));
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException());

        var result = await Share(notebook.Id, "sam");

        Assert.True(result.IsSuccess);
        Assert.Equal(firstGrant, result.Value!.GrantedAtUtc);
        Assert.Equal("sam", result.Value.Recipient);
        Assert.Single(_scenario.Shares.Shares);
        Assert.Equal(1, _scenario.UnitOfWork.SaveChangesCount);
        Assert.Equal(1, _scenario.UnitOfWork.DiscardChangesCount);
    }

    [Fact]
    public async Task A_racing_grant_with_a_different_role_discards_the_failed_add_and_updates_the_role()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        var firstGrant = DateTimeOffset.UnixEpoch;

        _scenario.UnitOfWork.OnSave = () =>
        {
            _scenario.Shares.Seed(
                NotebookShare.Create(notebook.Id, reader.UserName, reader.Id, NotebookRole.Read, firstGrant));
            _scenario.UnitOfWork.SaveFailure = null;
            _scenario.UnitOfWork.OnSave = null;
        };
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException());

        var result = await Share(notebook.Id, "sam", NotebookRoleNames.Write);

        Assert.True(result.IsSuccess);
        Assert.Equal(NotebookRoleNames.Write, result.Value!.Role);
        Assert.Equal(firstGrant, result.Value.GrantedAtUtc);
        Assert.Equal(1, _scenario.UnitOfWork.DiscardChangesCount);
        Assert.Equal(2, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task A_share_that_vanishes_after_the_constraint_violation_reports_a_conflict()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddUser("sam");
        _scenario.UnitOfWork.OnSave = _scenario.Notebooks.Commit;
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException());

        var result = await Share(notebook.Id, "sam");

        Assert.Equal(CommonErrors.ConcurrencyConflict, result.Error);
        Assert.Equal(1, _scenario.UnitOfWork.DiscardChangesCount);
    }

    [Fact]
    public async Task The_user_name_is_matched_case_insensitively()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddUser("sam");

        Assert.True((await Share(notebook.Id, "  SAM ")).IsSuccess);
    }

    [Fact]
    public async Task Sharing_with_an_unregistered_identifier_succeeds_as_a_pending_share()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Share(notebook.Id, "future@example.com", NotebookRoleNames.Write);

        Assert.True(result.IsSuccess);
        Assert.Equal("future@example.com", result.Value!.Recipient);
        Assert.Equal(NotebookRoleNames.Write, result.Value.Role);
        var share = Assert.Single(_scenario.Shares.Shares);
        Assert.True(share.IsPending);
        Assert.Equal("future@example.com", share.RecipientIdentifier);
    }

    [Fact]
    public async Task Revoking_a_pending_share_removes_it()
    {
        var notebook = _scenario.AddNotebook();
        await Share(notebook.Id, "future@example.com");

        var result = await Revoke(notebook.Id, "future@example.com");

        Assert.True(result.IsSuccess);
        Assert.Empty(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task The_owner_cannot_share_with_itself()
    {
        var notebook = _scenario.AddNotebook();

        Assert.Equal(NotebookErrors.ShareOwner, (await Share(notebook.Id, "tom")).Error);
        Assert.Empty(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task A_manage_collaborator_cannot_share_with_the_owner_by_email_either()
    {
        var notebook = _scenario.AddNotebook();
        var collaborator = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, collaborator, NotebookRole.Manage);
        _scenario.CurrentUser.UserId = collaborator.Id;

        var result = await Share(notebook.Id, "tom@example.com");

        Assert.Equal(NotebookErrors.ShareOwner, result.Error);
        Assert.Single(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task Another_account_cannot_share_the_notebook()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddUser("sam");
        var stranger = _scenario.AddUser("kim");
        _scenario.CurrentUser.UserId = stranger.Id;

        Assert.Equal(NotebookErrors.NotFound, (await Share(notebook.Id, "sam")).Error);
        Assert.Empty(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task A_trashed_notebook_cannot_be_shared()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddUser("sam");
        notebook.MoveToTrash(_scenario.Clock.Now);

        Assert.Equal(NotebookErrors.InTrash, (await Share(notebook.Id, "sam")).Error);
    }

    [Fact]
    public async Task Revoking_removes_the_share_and_its_access()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader);

        var result = await Revoke(notebook.Id, "sam");

        Assert.True(result.IsSuccess);
        Assert.False(await _scenario.Shares.IsSharedWithAsync(notebook.Id, reader.Id, CancellationToken.None));
    }

    [Fact]
    public async Task Revoking_a_share_that_does_not_exist_is_idempotent()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddUser("sam");

        Assert.True((await Revoke(notebook.Id, "sam")).IsSuccess);
        Assert.Equal(0, _scenario.UnitOfWork.SaveChangesCount);
    }

    [Fact]
    public async Task Revoking_a_share_that_was_already_deleted_is_idempotent()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        var share = _scenario.AddShare(notebook, reader);

        _scenario.UnitOfWork.OnSave = () => _scenario.Shares.Remove(share);
        _scenario.UnitOfWork.SaveFailure = new ConcurrencyConflictException(new InvalidOperationException());

        Assert.True((await Revoke(notebook.Id, "sam")).IsSuccess);
        Assert.Empty(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task Revoking_from_an_unknown_account_changes_nothing()
    {
        var notebook = _scenario.AddNotebook();
        _scenario.AddUser("sam");
        var reader = _scenario.Users.Users.Single(user => user.UserName == "sam");
        _scenario.AddShare(notebook, reader);

        Assert.True((await Revoke(notebook.Id, "nobody")).IsSuccess);
        Assert.Single(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task Another_account_cannot_revoke_a_share()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader);
        var stranger = _scenario.AddUser("kim");
        _scenario.CurrentUser.UserId = stranger.Id;

        Assert.Equal(NotebookErrors.NotFound, (await Revoke(notebook.Id, "sam")).Error);
        Assert.Single(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task The_owner_lists_the_accounts_it_shared_with()
    {
        var notebook = _scenario.AddNotebook();
        var first = _scenario.AddUser("sam");
        var second = _scenario.AddUser("kim");
        _scenario.AddShare(notebook, first, grantedAtUtc: DateTimeOffset.UnixEpoch);
        _scenario.AddShare(notebook, second, grantedAtUtc: DateTimeOffset.UnixEpoch.AddMinutes(1));

        var result = await ListShares(notebook.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(["kim", "sam"], result.Value!.Select(share => share.Recipient));
    }

    [Fact]
    public async Task Only_the_owner_can_list_the_shares()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader);
        _scenario.CurrentUser.UserId = reader.Id;

        Assert.Equal(NotebookErrors.NotFound, (await ListShares(notebook.Id)).Error);
    }

    [Fact]
    public async Task A_recipient_lists_the_notebooks_shared_with_it()
    {
        var notebook = _scenario.AddNotebook("my-notes", "My Notes");
        var reader = _scenario.AddUser("sam");
        _scenario.AddShare(notebook, reader);
        _scenario.CurrentUser.UserId = reader.Id;

        var result = await ListShared(1, NotebookPaging.DefaultPageSize);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, result.Value!.TotalCount);
        var item = Assert.Single(result.Value.Items);
        Assert.Equal(notebook.Id, item.Id);
        Assert.Equal("tom", item.OwnerUserName);
        Assert.Equal("my-notes", item.Slug);
    }

    [Fact]
    public async Task A_recipient_does_not_see_another_recipients_shares()
    {
        var notebook = _scenario.AddNotebook();
        var reader = _scenario.AddUser("sam");
        var other = _scenario.AddUser("kim");
        _scenario.AddShare(notebook, reader);
        _scenario.CurrentUser.UserId = other.Id;

        var result = await ListShared(1, NotebookPaging.DefaultPageSize);

        Assert.True(result.IsSuccess);
        Assert.Equal(0, result.Value!.TotalCount);
    }

    [Fact]
    public async Task The_shared_listing_pages()
    {
        for (var index = 0; index < 3; index++)
        {
            var notebook = _scenario.AddNotebook($"notes-{index}", $"Notes {index}", DateTimeOffset.UnixEpoch.AddMinutes(index));
            _scenario.AddShare(notebook, _scenario.Owner);
        }

        var page = await ListShared(2, 2);

        Assert.True(page.IsSuccess);
        Assert.Equal(3, page.Value!.TotalCount);
        Assert.Single(page.Value.Items);
        Assert.Equal(2, page.Value.TotalPages);
    }

    [Fact]
    public async Task The_shared_listing_is_ordered_by_grant_time()
    {
        var olderGrant = _scenario.AddNotebook("older", "Older", DateTimeOffset.UnixEpoch.AddHours(1));
        var newerGrant = _scenario.AddNotebook("newer", "Newer", DateTimeOffset.UnixEpoch);
        _scenario.AddShare(olderGrant, _scenario.Owner, grantedAtUtc: DateTimeOffset.UnixEpoch);
        _scenario.AddShare(newerGrant, _scenario.Owner, grantedAtUtc: DateTimeOffset.UnixEpoch.AddMinutes(1));

        var result = await ListShared(1, NotebookPaging.DefaultPageSize);

        Assert.True(result.IsSuccess);
        Assert.Equal([newerGrant.Id, olderGrant.Id], result.Value!.Items.Select(item => item.Id));
    }

    [Fact]
    public async Task An_anonymous_caller_has_no_shared_listing()
    {
        _scenario.CurrentUser.UserId = null;

        Assert.Equal(SharpNote.Application.Auth.AuthErrors.InvalidToken, (await ListShared(1, NotebookPaging.DefaultPageSize)).Error);
    }

    private Task<Result<NotebookShareResponse>> Share(Guid notebookId, string userName, string role = NotebookRoleNames.Read)
        => new ShareNotebookCommandHandler(
                _scenario.CurrentUser,
                _scenario.Users,
                _scenario.Notebooks,
                _scenario.Shares,
                _scenario.UnitOfWork,
                _scenario.Clock)
            .Handle(new ShareNotebookCommand(notebookId, userName, role), CancellationToken.None);

    private Task<Result> Revoke(Guid notebookId, string userName)
        => new RevokeNotebookShareCommandHandler(
                _scenario.CurrentUser,
                _scenario.Users,
                _scenario.Notebooks,
                _scenario.Shares,
                _scenario.UnitOfWork)
            .Handle(new RevokeNotebookShareCommand(notebookId, userName), CancellationToken.None);

    private Task<Result<IReadOnlyList<NotebookShareResponse>>> ListShares(Guid notebookId)
        => new ListNotebookSharesQueryHandler(
                _scenario.CurrentUser,
                _scenario.Users,
                _scenario.Notebooks,
                _scenario.Shares)
            .Handle(new ListNotebookSharesQuery(notebookId), CancellationToken.None);

    private Task<Result<PagedResponse<NotebookSummaryResponse>>> ListShared(int page, int pageSize, string? search = null, string? sort = null)
        => new ListSharedNotebooksQueryHandler(
                _scenario.CurrentUser,
                _scenario.Users,
                _scenario.Shares)
            .Handle(new ListSharedNotebooksQuery(page, pageSize, search, sort), CancellationToken.None);
}
