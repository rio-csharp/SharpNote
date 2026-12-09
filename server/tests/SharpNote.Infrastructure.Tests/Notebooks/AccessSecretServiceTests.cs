using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;

namespace SharpNote.Infrastructure.Tests.Notebooks;

public class AccessSecretServiceTests
{
    private readonly AccessSecretService _secrets = new(TestAccessCodeProtector.Create());

    [Fact]
    public void An_issued_code_is_readable_and_well_formed()
    {
        var issued = _secrets.IssueCode().Reveal();
        var normalized = NotebookAccessCodeFormat.Normalize(issued);

        Assert.True(NotebookAccessCodeFormat.IsWellFormed(normalized));
        Assert.Contains(NotebookAccessCodeFormat.Separator, issued);
        Assert.Equal(NotebookAccessCodeFormat.Format(normalized), issued);
    }

    [Fact]
    public void Issued_codes_do_not_repeat()
    {
        var codes = Enumerable.Range(0, 50).Select(_ => _secrets.IssueCode()).ToList();

        Assert.Equal(codes.Count, codes.Distinct().Count());
    }
}
