using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookAccessCodeTests
{
    private static readonly Guid NotebookId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 8, 30, 0, TimeSpan.Zero);
    private static readonly string Hash = new('a', NotebookAccessCode.CodeHashLength);

    [Fact]
    public void A_new_code_is_enabled_and_stamped()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Hash, Now);

        Assert.Equal(NotebookId, accessCode.NotebookId);
        Assert.Equal(Hash, accessCode.CodeHash);
        Assert.True(accessCode.Enabled);
        Assert.Equal(Now, accessCode.CreatedAtUtc);
        Assert.Equal(Now, accessCode.UpdatedAtUtc);
    }

    [Fact]
    public void A_code_needs_a_notebook()
        => Assert.Throws<ArgumentException>(() => NotebookAccessCode.Issue(Guid.Empty, Hash, Now));

    [Fact]
    public void A_code_hash_must_be_the_expected_length()
    {
        Assert.Throws<ArgumentException>(() => NotebookAccessCode.Issue(NotebookId, "short", Now));
        Assert.Throws<ArgumentException>(() => NotebookAccessCode.Issue(NotebookId, new string('a', NotebookAccessCode.CodeHashLength + 1), Now));
    }

    [Fact]
    public void Rotating_replaces_the_hash_and_keeps_the_creation_stamp()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Hash, Now);
        var rotatedHash = new string('b', NotebookAccessCode.CodeHashLength);

        accessCode.Rotate(rotatedHash, Now.AddMinutes(5));

        Assert.Equal(rotatedHash, accessCode.CodeHash);
        Assert.True(accessCode.Enabled);
        Assert.Equal(Now, accessCode.CreatedAtUtc);
        Assert.Equal(Now.AddMinutes(5), accessCode.UpdatedAtUtc);
    }

    [Fact]
    public void Rotating_a_disabled_code_enables_it_again()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Hash, Now);
        accessCode.Disable(Now.AddMinutes(1));

        accessCode.Rotate(new string('b', NotebookAccessCode.CodeHashLength), Now.AddMinutes(2));

        Assert.True(accessCode.Enabled);
    }

    [Fact]
    public void Disabling_keeps_the_hash_and_stamps_the_change()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Hash, Now);

        accessCode.Disable(Now.AddMinutes(3));

        Assert.False(accessCode.Enabled);
        Assert.Equal(Hash, accessCode.CodeHash);
        Assert.Equal(Now, accessCode.CreatedAtUtc);
        Assert.Equal(Now.AddMinutes(3), accessCode.UpdatedAtUtc);
    }

    [Fact]
    public void A_rotated_hash_must_be_the_expected_length()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Hash, Now);

        Assert.Throws<ArgumentException>(() => accessCode.Rotate("short", Now));
    }
}
