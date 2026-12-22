using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookAccessCodeTests
{
    private static readonly Guid NotebookId = Guid.CreateVersion7();
    private static readonly DateTimeOffset IssuedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Issuing_creates_an_access_code_keyed_by_notebook_id()
    {
        var code = NotebookAccessCode.Issue(NotebookId, "v1:default:ciphertext", IssuedAt);

        Assert.Equal(NotebookId, code.NotebookId);
        Assert.Equal("v1:default:ciphertext", code.ProtectedCode);
        Assert.Equal(IssuedAt, code.CreatedAtUtc);
        Assert.Equal(IssuedAt, code.UpdatedAtUtc);
    }

    [Fact]
    public void Rotating_replaces_ciphertext_and_advances_updated_at()
    {
        var code = NotebookAccessCode.Issue(NotebookId, "v1:default:old", IssuedAt);
        var rotatedAt = IssuedAt.AddMinutes(10);

        code.Rotate("v1:default:new", rotatedAt);

        Assert.Equal("v1:default:new", code.ProtectedCode);
        Assert.Equal(IssuedAt, code.CreatedAtUtc);
        Assert.Equal(rotatedAt, code.UpdatedAtUtc);

        code.Rotate("v1:default:older-clock", IssuedAt.AddMinutes(5));
        Assert.Equal(rotatedAt, code.UpdatedAtUtc);
    }

    [Fact]
    public void Empty_notebook_id_or_blank_ciphertext_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => NotebookAccessCode.Issue(Guid.Empty, "v1:default:ct", IssuedAt));
        Assert.ThrowsAny<ArgumentException>(() => NotebookAccessCode.Issue(NotebookId, "  ", IssuedAt));
    }
}
