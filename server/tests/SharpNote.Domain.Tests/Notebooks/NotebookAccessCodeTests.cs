using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookAccessCodeTests
{
    private static readonly Guid NotebookId = Guid.CreateVersion7();
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 8, 30, 0, TimeSpan.Zero);
    private const string ProtectedCode = "v1:default:encrypted-code";
    private const string RotatedProtectedCode = "v1:default:rotated-encrypted-code";

    [Fact]
    public void A_new_code_is_enabled_and_stamped()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, ProtectedCode, Now);

        Assert.Equal(NotebookId, accessCode.NotebookId);
        Assert.Equal(ProtectedCode, accessCode.ProtectedCode);
        Assert.True(accessCode.Enabled);
        Assert.Equal(Now, accessCode.CreatedAtUtc);
        Assert.Equal(Now, accessCode.UpdatedAtUtc);
    }

    [Fact]
    public void A_code_needs_a_notebook() =>
        Assert.Throws<ArgumentException>(() => NotebookAccessCode.Issue(Guid.Empty, ProtectedCode, Now));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void A_code_requires_a_protected_value(string value) =>
        Assert.Throws<ArgumentException>(() => NotebookAccessCode.Issue(NotebookId, value, Now));

    [Fact]
    public void Rotating_replaces_the_code_and_keeps_the_creation_stamp()
    {
        var accessCode = NotebookAccessCode.Issue(NotebookId, ProtectedCode, Now);

        accessCode.Rotate(RotatedProtectedCode, Now.AddMinutes(5));

        Assert.Equal(RotatedProtectedCode, accessCode.ProtectedCode);
        Assert.True(accessCode.Enabled);
        Assert.Equal(Now, accessCode.CreatedAtUtc);
        Assert.Equal(Now.AddMinutes(5), accessCode.UpdatedAtUtc);
    }
}
