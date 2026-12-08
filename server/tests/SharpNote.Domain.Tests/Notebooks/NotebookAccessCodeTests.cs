using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookAccessCodeTests
{
    private static readonly Guid NotebookId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 8, 30, 0, TimeSpan.Zero);
    private static readonly AccessCode Code = AccessCode.Parse("ABCD-EFGH-JKMN-PQRS");
    private static readonly AccessCode RotatedCode = AccessCode.Parse("ZYXW-VTSR-QPNM-KJHG");

    [Fact]
    public void A_new_code_is_enabled_and_stamped()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Code, Now);

        Assert.Equal(NotebookId, accessCode.NotebookId);
        Assert.Equal(Code, accessCode.Code);
        Assert.True(accessCode.Enabled);
        Assert.Equal(Now, accessCode.CreatedAtUtc);
        Assert.Equal(Now, accessCode.UpdatedAtUtc);
    }

    [Fact]
    public void A_code_needs_a_notebook()
        => Assert.Throws<ArgumentException>(() => NotebookAccessCode.Issue(Guid.Empty, Code, Now));

    [Fact]
    public void Rotating_replaces_the_code_and_keeps_the_creation_stamp()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Code, Now);

        accessCode.Rotate(RotatedCode, Now.AddMinutes(5));

        Assert.Equal(RotatedCode, accessCode.Code);
        Assert.True(accessCode.Enabled);
        Assert.Equal(Now, accessCode.CreatedAtUtc);
        Assert.Equal(Now.AddMinutes(5), accessCode.UpdatedAtUtc);
    }

    [Fact]
    public void Rotating_a_disabled_code_enables_it_again()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Code, Now);
        accessCode.Disable(Now.AddMinutes(1));

        accessCode.Rotate(RotatedCode, Now.AddMinutes(2));

        Assert.True(accessCode.Enabled);
    }

    [Fact]
    public void Disabling_keeps_the_code_and_stamps_the_change()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, Code, Now);

        accessCode.Disable(Now.AddMinutes(3));

        Assert.False(accessCode.Enabled);
        Assert.Equal(Code, accessCode.Code);
        Assert.Equal(Now, accessCode.CreatedAtUtc);
        Assert.Equal(Now.AddMinutes(3), accessCode.UpdatedAtUtc);
    }
}
