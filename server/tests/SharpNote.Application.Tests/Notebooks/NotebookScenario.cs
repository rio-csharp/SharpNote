using SharpNote.Application.Auth.Abstractions;
using SharpNote.Application.Auth.Shared;
using SharpNote.Application.Notebooks.Abstractions;
using SharpNote.Application.Notebooks.Shared;
using SharpNote.Application.Tests.Fakes;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Notebooks;

internal sealed class NotebookScenario
{
    public NotebookScenario()
    {
        Owner = AddUser("tom");
        CurrentUser.UserId = Owner.Id;
        Notebooks.ShareRoleOf = (notebookId, userId) => Shares.FindAsync(notebookId, userId, CancellationToken.None).Result?.Role;
        Shares.NotebookWithOwner = notebookId =>
            Notebooks.Notebooks.FirstOrDefault(candidate => candidate.Id == notebookId) is { } notebook
                ? (notebook, Users.Users.Single(user => user.Id == notebook.OwnerId))
                : null;
        UnitOfWork.OnSave = () =>
        {
            Notebooks.Commit();
            Shares.Commit();
        };
    }

    public FakeUserRepository Users { get; } = new();

    public FakeNotebookRepository Notebooks { get; } = new();

    public FakeNotebookShareRepository Shares { get; } = new();

    public FakeNotebookAccessRepository Access { get; } = new();

    public FakeAccessSecretService Secrets { get; } = new();

    public MutableTimeProvider Clock { get; } = new(DateTimeOffset.UnixEpoch);

    public FakeUnitOfWork UnitOfWork { get; } = new();

    public FakeCurrentUserAccessor CurrentUser { get; } = new();

    public ICurrentUserService CurrentUserService => new CurrentUserService(CurrentUser, Users);

    public INotebookAccessResolver AccessResolver => new NotebookAccessResolver(CurrentUserService, Notebooks);

    public INotebookAccessCodeVerifier AccessCodeVerifier => new NotebookAccessCodeVerifier(Access, Secrets);

    public INotebookReadAccessEvaluator ReadAccessEvaluator => new NotebookReadAccessEvaluator(Shares, AccessCodeVerifier);

    public User Owner { get; }

    public User AddUser(string userName)
    {
        var user = User.Create(userName, $"{userName}@example.com", userName, "hashed:Passw0rd!", DateTimeOffset.UnixEpoch);
        Users.Seed(user);
        Notebooks.OwnedBy(user.Id, userName);

        return user;
    }

    public Notebook AddNotebook(string slug = "notes", string title = "Notes", Guid? ownerId = null, string? description = null)
    {
        var notebook = Notebook.Create(ownerId ?? Owner.Id, title, description, slug, DateTimeOffset.UnixEpoch);
        Notebooks.Seed(notebook);

        return notebook;
    }

    public Notebook AddNotebook(string slug, string title, DateTimeOffset updatedAtUtc)
    {
        var notebook = AddNotebook(slug, title);

        // A no-op metadata update leaves the timestamp untouched, so stamp the notebook through real visibility changes.
        notebook.ChangeVisibility(NotebookVisibility.Public, updatedAtUtc);
        notebook.ChangeVisibility(NotebookVisibility.Private, updatedAtUtc);

        return notebook;
    }

    public Notebook AddNotebook(
        NotebookVisibility visibility,
        string slug = "notes",
        string title = "Notes",
        DateTimeOffset? updatedAtUtc = null
    )
    {
        var notebook = AddNotebook(slug, title);
        notebook.ChangeVisibility(visibility, updatedAtUtc ?? DateTimeOffset.UnixEpoch);

        return notebook;
    }

    public NotebookShare AddShare(
        Notebook notebook,
        User recipient,
        NotebookRole role = NotebookRole.Read,
        DateTimeOffset? grantedAtUtc = null
    )
    {
        var share = NotebookShare.Create(notebook.Id, recipient.UserName, recipient.Id, role, grantedAtUtc ?? Clock.Now);
        Shares.Seed(share);
        Shares.SeedIncoming(recipient.Id, SummaryOf(notebook, share.Role), share.GrantedAtUtc);

        return share;
    }

    public NotebookAccessCode AddAccessCode(
        Notebook notebook,
        string code = FakeAccessSecretService.DefaultCode,
        DateTimeOffset? issuedAtUtc = null
    )
    {
        var accessCode = NotebookAccessCode.Issue(
            notebook.Id,
            Secrets.Protect(notebook.Id, AccessCode.Parse(code)),
            issuedAtUtc ?? Clock.Now
        );

        Access.Seed(accessCode);

        return accessCode;
    }

    public NotebookSummaryData SummaryOf(Notebook notebook, NotebookRole? role = null)
    {
        var owner = Users.Users.Single(user => user.Id == notebook.OwnerId);
        return new(
            notebook.Id,
            owner.UserName,
            owner.DisplayName,
            notebook.Slug,
            notebook.Title,
            notebook.Visibility,
            notebook.UpdatedAtUtc,
            notebook.Description,
            role
        );
    }
}
