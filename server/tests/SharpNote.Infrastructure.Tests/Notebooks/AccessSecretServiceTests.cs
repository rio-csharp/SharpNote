using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;

namespace SharpNote.Infrastructure.Tests.Notebooks;

public class AccessSecretServiceTests
{
    private readonly AccessSecretService _secrets = new();

    [Fact]
    public void An_issued_code_is_readable_and_well_formed()
    {
        var issued = _secrets.IssueCode();
        var normalized = NotebookAccessCodeFormat.Normalize(issued.Value);

        Assert.True(NotebookAccessCodeFormat.IsWellFormed(normalized));
        Assert.Contains(NotebookAccessCodeFormat.Separator, issued.Value);
        Assert.Equal(NotebookAccessCodeFormat.Format(normalized), issued.Value);
    }

    [Fact]
    public void Issued_codes_do_not_repeat()
    {
        var codes = Enumerable.Range(0, 50).Select(_ => _secrets.IssueCode().Value).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }

    [Fact]
    public void A_presented_code_reduces_to_the_stored_hash()
    {
        var issued = _secrets.IssueCode();
        var presented = $"  {NotebookAccessCodeFormat.Normalize(issued.Value).ToLowerInvariant()}  ";

        Assert.True(_secrets.HashEquals(issued.Hash, _secrets.HashPresentedCode(presented)));
        Assert.False(_secrets.HashEquals(issued.Hash, _secrets.HashPresentedCode("ZZZZ-ZZZZ-ZZZZ-ZZZZ")));
    }

    [Fact]
    public void A_malformed_code_has_no_hash()
    {
        Assert.Null(_secrets.HashPresentedCode(null));
        Assert.Null(_secrets.HashPresentedCode("short"));
        Assert.Null(_secrets.HashPresentedCode(new string('A', NotebookAccessCodeFormat.Length * 4)));
    }

    [Fact]
    public void Hashes_are_compared_without_a_prefix_match()
    {
        var issued = _secrets.IssueCode();

        Assert.False(_secrets.HashEquals(issued.Hash, issued.Hash[..^1]));
        Assert.False(_secrets.HashEquals(null, issued.Hash));
        Assert.False(_secrets.HashEquals(issued.Hash, null));
    }
}