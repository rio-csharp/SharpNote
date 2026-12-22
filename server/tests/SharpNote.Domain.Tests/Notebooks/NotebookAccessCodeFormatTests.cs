using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookAccessCodeFormatTests
{
    [Theory]
    [InlineData("ABCD-EFGH-JKMN-PQRS", "ABCDEFGHJKMNPQRS")]
    [InlineData("abcd efgh jkmn pqrs", "ABCDEFGHJKMNPQRS")]
    [InlineData("  ABCDEFGHJKMNPQRS  ", "ABCDEFGHJKMNPQRS")]
    [InlineData("ABCD\tEFGH-JKMN-PQRS", "ABCDEFGHJKMNPQRS")]
    public void Normalize_keeps_only_the_significant_characters(string value, string expected) =>
        Assert.Equal(expected, NotebookAccessCodeFormat.Normalize(value));

    [Theory]
    [InlineData("ABCD-EFGH-IJKL-MNOP")]
    [InlineData("ABCD-EFGH-JKMN-PQRU")]
    [InlineData("ABCD-EFGH-JKMN-PQRO")]
    public void Characters_outside_crockford_base32_are_rejected(string value) =>
        Assert.False(NotebookAccessCodeFormat.IsWellFormed(NotebookAccessCodeFormat.Normalize(value)));

    [Fact]
    public void Normalize_tolerates_a_missing_value()
    {
        Assert.Equal(string.Empty, NotebookAccessCodeFormat.Normalize(null));
        Assert.Equal(string.Empty, NotebookAccessCodeFormat.Normalize("  "));
    }

    [Fact]
    public void A_generated_code_is_well_formed()
    {
        var code = new string(NotebookAccessCodeFormat.Alphabet.Take(NotebookAccessCodeFormat.Length).ToArray());

        Assert.True(NotebookAccessCodeFormat.IsWellFormed(code));
    }

    [Theory]
    [InlineData("")]
    [InlineData("SHORT")]
    [InlineData("ABCDEFGHJKMNPQRSX")]
    [InlineData("ABCDEFGHJKMNPQRU")]
    public void A_code_outside_the_alphabet_or_length_is_not_well_formed(string code) =>
        Assert.False(NotebookAccessCodeFormat.IsWellFormed(NotebookAccessCodeFormat.Normalize(code)));

    [Fact]
    public void Format_groups_the_code_for_reading() =>
        Assert.Equal("ABCD-EFGH-JKMN-PQRS", NotebookAccessCodeFormat.Format("ABCDEFGHJKMNPQRS"));

    [Fact]
    public void Format_requires_a_code() => Assert.Throws<ArgumentException>(() => NotebookAccessCodeFormat.Format("  "));
}
