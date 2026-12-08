using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookShareTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UnixEpoch.AddDays(100);

    [Fact]
    public void Create_sets_the_expected_values()
    {
        var notebookId = Guid.CreateVersion7();
        var recipientId = Guid.CreateVersion7();

        var share = NotebookShare.Create(notebookId, "sam", recipientId, NotebookRole.Read, Now);

        Assert.Equal(notebookId, share.NotebookId);
        Assert.Equal("sam", share.RecipientIdentifier);
        Assert.Equal(recipientId, share.RecipientId);
        Assert.False(share.IsPending);
        Assert.Equal(Now, share.GrantedAtUtc);
        Assert.Equal(7, share.Id.Version);
    }

    [Fact]
    public void Create_allows_a_pending_share_without_an_account()
    {
        var notebookId = Guid.CreateVersion7();

        var share = NotebookShare.Create(notebookId, "sam@example.com", null, NotebookRole.Write, Now);

        Assert.Equal("sam@example.com", share.RecipientIdentifier);
        Assert.Null(share.RecipientId);
        Assert.True(share.IsPending);
    }

    [Fact]
    public void Claim_attaches_an_account_to_a_pending_share_once()
    {
        var recipientId = Guid.CreateVersion7();
        var share = NotebookShare.Create(Guid.CreateVersion7(), "sam@example.com", null, NotebookRole.Read, Now);

        share.Claim(recipientId);

        Assert.Equal(recipientId, share.RecipientId);
        Assert.False(share.IsPending);
        Assert.Throws<InvalidOperationException>(() => share.Claim(Guid.CreateVersion7()));
    }

    [Fact]
    public void Create_requires_a_notebook_and_valid_recipient()
    {
        Assert.Throws<ArgumentException>(() => NotebookShare.Create(Guid.Empty, "sam", Guid.CreateVersion7(), NotebookRole.Read, Now));
        Assert.Throws<ArgumentException>(() => NotebookShare.Create(Guid.CreateVersion7(), "  ", null, NotebookRole.Read, Now));
        Assert.Throws<ArgumentException>(() => NotebookShare.Create(Guid.CreateVersion7(), "sam", Guid.Empty, NotebookRole.Read, Now));
    }
}
