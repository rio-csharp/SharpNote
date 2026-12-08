using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class AccessCodeTests
{
    private const string Text = "ABCD-EFGH-JKMN-PQRS";

    [Fact]
    public void Parsing_normalizes_and_formats_the_code()
    {
        Assert.Equal(Text, AccessCode.Parse("  abcdefghjkmnpqrs ").Reveal());
        Assert.Equal(Text, AccessCode.Parse("abcd efgh-jkmn-pqrs").Reveal());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("short")]
    [InlineData("UUUU-UUUU-UUUU-UUUU")]
    public void A_malformed_code_is_rejected(string? value)
    {
        Assert.Throws<ArgumentException>(() => AccessCode.Parse(value));
        Assert.False(AccessCode.TryParse(value, out _));
    }

    [Fact]
    public void Codes_with_the_same_text_are_equal()
    {
        Assert.Equal(AccessCode.Parse(Text), AccessCode.Parse(Text.ToLowerInvariant()));
        Assert.NotEqual(AccessCode.Parse(Text), AccessCode.Parse("ZYXW-VTSR-QPNM-KJHG"));
    }

    [Fact]
    public void A_presented_code_matches_regardless_of_case_or_separators()
    {
        var code = AccessCode.Parse(Text);

        Assert.True(code.Matches("abcdefghjkmnpqrs"));
        Assert.True(code.Matches($"  {Text.ToLowerInvariant()}  "));
        Assert.False(code.Matches("ZZZZ-ZZZZ-ZZZZ-ZZZZ"));
    }

    [Fact]
    public void A_malformed_or_missing_presented_code_never_matches()
    {
        var code = AccessCode.Parse(Text);

        Assert.False(code.Matches(null));
        Assert.False(code.Matches(""));
        Assert.False(code.Matches("short"));
    }

    [Fact]
    public void The_text_form_never_discloses_the_code()
    {
        var code = AccessCode.Parse(Text);

        Assert.DoesNotContain("ABCD", code.ToString());
        Assert.DoesNotContain("ABCD", $"{code}");
        Assert.DoesNotContain("PQRS", code.ToString());
    }
}
