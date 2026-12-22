using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookShareTests
{
    private static readonly Guid NotebookId = Guid.CreateVersion7();
    private static readonly Guid RecipientId = Guid.CreateVersion7();
    private static readonly DateTimeOffset GrantedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Creating_a_share_binds_notebook_and_recipient()
    {
        var share = NotebookShare.Create(NotebookId, RecipientId, GrantedAt);

        Assert.Equal(NotebookId, share.NotebookId);
        Assert.Equal(RecipientId, share.RecipientId);
        Assert.Equal(GrantedAt, share.GrantedAtUtc);
    }

    [Fact]
    public void Empty_identifiers_are_rejected()
    {
        Assert.Throws<ArgumentException>(() => NotebookShare.Create(Guid.Empty, RecipientId, GrantedAt));
        Assert.Throws<ArgumentException>(() => NotebookShare.Create(NotebookId, Guid.Empty, GrantedAt));
    }
}
