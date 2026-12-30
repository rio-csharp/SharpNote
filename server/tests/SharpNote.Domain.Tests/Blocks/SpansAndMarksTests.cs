using SharpNote.Domain.Blocks;

namespace SharpNote.Domain.Tests.Blocks;

public class SpansAndMarksTests
{
    [Fact]
    public void Spans_preserves_adjacent_formulas_and_audio_buttons_with_identical_marks()
    {
        var audio = Mark.CreateAudioButton("/api/media/example");
        var spans = Spans.Create([
            new TextSpan("x^2", [Mark.Bold, Mark.Math]),
            new TextSpan("3", [Mark.Bold, Mark.Math]),
            new TextSpan("Play", [audio]),
            new TextSpan("Play", [audio]),
        ]);

        Assert.Equal(["x^2", "3", "Play", "Play"], spans.Items.Select(span => span.Text));
    }

    [Fact]
    public void Spans_merges_adjacent_identical_marks_and_normalizes_newlines()
    {
        var spans = Spans.Create([
            new TextSpan("Hello\r\n", [Mark.Italic, Mark.Bold]),
            new TextSpan("", [Mark.Bold]),
            new TextSpan("World", [Mark.Bold, Mark.Italic, Mark.Bold]),
            new TextSpan("!", []),
        ]);

        Assert.Equal(2, spans.Items.Count);
        Assert.Equal("Hello\nWorld", spans.Items[0].Text);
        Assert.Equal([Mark.Bold, Mark.Italic], spans.Items[0].Marks);
        Assert.Equal("!", spans.Items[1].Text);
        Assert.Empty(spans.Items[1].Marks);
        Assert.Equal("Hello\nWorld!", spans.ToPlainText());
    }

    [Theory]
    [InlineData("https://example.com/docs")]
    [InlineData("http://localhost:5173/page")]
    [InlineData("mailto:test@example.com")]
    [InlineData("#section-1")]
    public void CreateLink_accepts_safe_urls_and_anchors(string href)
    {
        var mark = Mark.CreateLink(href);

        Assert.Equal(MarkKinds.Link, mark.Kind);
        Assert.Equal(href, mark.Href);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,<script>alert(1)</script>")]
    [InlineData("#")]
    [InlineData("/relative/path")]
    public void CreateLink_rejects_unsafe_or_invalid_urls(string href)
    {
        Assert.Throws<ArgumentException>(() => Mark.CreateLink(href));
    }

    [Fact]
    public void CreateFootnoteRef_validates_identifier()
    {
        var mark = Mark.CreateFootnoteRef(" note-1 ");

        Assert.Equal(MarkKinds.FootnoteRef, mark.Kind);
        Assert.Equal("note-1", mark.FootnoteId);
        Assert.Throws<ArgumentException>(() => Mark.CreateFootnoteRef(" "));
        Assert.Throws<ArgumentException>(() => Mark.CreateFootnoteRef("bad id"));
    }
}
