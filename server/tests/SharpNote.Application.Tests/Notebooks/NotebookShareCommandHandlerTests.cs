using SharpNote.Application.Common;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Application.Notebooks;
using SharpNote.Application.Notebooks.LeaveSharedNotebook;
using SharpNote.Application.Notebooks.ListNotebookShares;
using SharpNote.Application.Notebooks.ListSharedNotebooks;
using SharpNote.Application.Notebooks.RevokeNotebookShare;
using SharpNote.Application.Notebooks.ShareNotebook;

namespace SharpNote.Application.Tests.Notebooks;

public class NotebookShareCommandHandlerTests
{
    private readonly NotebookScenario _scenario = new();

    [Fact]
    public async Task Owner_shares_with_registered_user_immediately_and_idempotently()
    {
        var notebook = _scenario.AddNotebook();
        var sam = _scenario.AddUser("sam");

        var first = await Share(notebook.Id, "sam");
        Assert.True(first.IsSuccess);
        Assert.Equal("sam", first.Value!.Recipient);
        Assert.Equal(_scenario.Clock.Now, first.Value.GrantedAtUtc);

        _scenario.Clock.Advance(TimeSpan.FromMinutes(5));
        var second = await Share(notebook.Id, "SAM");
        Assert.True(second.IsSuccess);
        Assert.Equal(first.Value.GrantedAtUtc, second.Value!.GrantedAtUtc);
        Assert.Single(_scenario.Shares.Shares);

        var listed = await new ListNotebookSharesQueryHandler(_scenario.AccessResolver, _scenario.Shares).Handle(
            new ListNotebookSharesQuery(notebook.Id),
            CancellationToken.None
        );
        Assert.True(listed.IsSuccess);
        Assert.Equal("sam", Assert.Single(listed.Value!).Recipient);
        Assert.Equal(sam.Id, _scenario.Shares.Shares.Single().RecipientId);
    }

    [Fact]
    public async Task Unknown_username_creates_no_grant()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Share(notebook.Id, "ghost");

        Assert.Equal(NotebookErrors.RecipientNotFound, result.Error);
        Assert.Empty(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task Owner_cannot_share_with_self()
    {
        var notebook = _scenario.AddNotebook();

        var result = await Share(notebook.Id, "tom");

        Assert.Equal(NotebookErrors.ShareOwner, result.Error);
        Assert.Empty(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task Direct_recipient_cannot_manage_shares()
    {
        var notebook = _scenario.AddNotebook();
        var sam = _scenario.AddUser("sam");
        _scenario.AddUser("lee");
        _scenario.AddShare(notebook, sam);
        _scenario.CurrentUser.UserId = sam.Id;

        Assert.Equal(NotebookErrors.NotFound, (await Share(notebook.Id, "lee")).Error);
        Assert.Equal(NotebookErrors.NotFound, (await Revoke(notebook.Id, "sam")).Error);
    }

    [Fact]
    public async Task Revoking_and_leaving_remove_only_that_recipient()
    {
        var notebook = _scenario.AddNotebook();
        var sam = _scenario.AddUser("sam");
        var lee = _scenario.AddUser("lee");
        _scenario.AddShare(notebook, sam);
        _scenario.AddShare(notebook, lee);

        Assert.True((await Revoke(notebook.Id, "sam")).IsSuccess);
        Assert.Equal(lee.Id, Assert.Single(_scenario.Shares.Shares).RecipientId);

        _scenario.CurrentUser.UserId = lee.Id;
        Assert.True((await Leave(notebook.Id)).IsSuccess);
        Assert.Empty(_scenario.Shares.Shares);
    }

    [Fact]
    public async Task Concurrent_duplicate_grant_returns_the_existing_grant()
    {
        var notebook = _scenario.AddNotebook();
        var sam = _scenario.AddUser("sam");
        _scenario.UnitOfWork.OnSave = () => _scenario.AddShare(notebook, sam);
        _scenario.UnitOfWork.SaveFailure = new UniqueConstraintViolationException(new InvalidOperationException());

        var result = await Share(notebook.Id, "sam");

        Assert.True(result.IsSuccess);
        Assert.Equal("sam", result.Value!.Recipient);
    }

    [Fact]
    public async Task Listing_shared_notebooks_returns_direct_grants_only()
    {
        var other = _scenario.AddUser("sam");
        var shared = _scenario.AddNotebook("shared", "Shared Notes", ownerId: other.Id);
        _scenario.AddShare(shared, _scenario.Owner);

        var result = await new ListSharedNotebooksQueryHandler(_scenario.CurrentUserService, _scenario.Shares).Handle(
            new ListSharedNotebooksQuery(1, 12),
            CancellationToken.None
        );

        Assert.True(result.IsSuccess);
        Assert.Equal(shared.Id, Assert.Single(result.Value!.Items).Id);
    }

    private Task<Result<NotebookShareResponse>> Share(Guid notebookId, string recipient) =>
        new ShareNotebookCommandHandler(
            _scenario.AccessResolver,
            _scenario.Users,
            _scenario.Shares,
            _scenario.UnitOfWork,
            _scenario.Clock
        ).Handle(new ShareNotebookCommand(notebookId, recipient), CancellationToken.None);

    private Task<Result> Revoke(Guid notebookId, string recipient) =>
        new RevokeNotebookShareCommandHandler(_scenario.AccessResolver, _scenario.Users, _scenario.Shares, _scenario.UnitOfWork).Handle(
            new RevokeNotebookShareCommand(notebookId, recipient),
            CancellationToken.None
        );

    private Task<Result> Leave(Guid notebookId) =>
        new LeaveSharedNotebookCommandHandler(
            _scenario.CurrentUserService,
            _scenario.Notebooks,
            _scenario.Shares,
            _scenario.UnitOfWork
        ).Handle(new LeaveSharedNotebookCommand(notebookId), CancellationToken.None);
}
