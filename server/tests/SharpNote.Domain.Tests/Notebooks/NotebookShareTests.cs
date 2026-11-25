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

        var share = NotebookShare.Create(notebookId, recipientId, NotebookRole.Read, Now);

        Assert.Equal(notebookId, share.NotebookId);
        Assert.Equal(recipientId, share.RecipientId);
        Assert.Equal(Now, share.GrantedAtUtc);
        Assert.Equal(7, share.Id.Version);
    }

    [Fact]
    public void Create_requires_a_notebook_and_a_recipient()
    {
        Assert.Throws<ArgumentException>(() => NotebookShare.Create(Guid.Empty, Guid.CreateVersion7(), NotebookRole.Read, Now));
        Assert.Throws<ArgumentException>(() => NotebookShare.Create(Guid.CreateVersion7(), Guid.Empty, NotebookRole.Read, Now));
    }
}
