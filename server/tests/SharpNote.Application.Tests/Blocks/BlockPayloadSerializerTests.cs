using System.Text.Json;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Common.Errors;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Tests.Blocks;

public class BlockPayloadSerializerTests
{
    private static JsonElement ParseJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.Clone();
    }

    [Theory]
    [InlineData(BlockTypes.Paragraph, """{"spans":[{"text":"Hello","marks":[{"kind":"bold"}]}]}""", "Hello")]
    [InlineData(BlockTypes.Heading, """{"level":6,"spans":[{"text":"Deep","marks":[]}]}""", "Deep")]
    [InlineData(BlockTypes.Quote, """{"spans":[{"text":"Quoted","marks":[]}]}""", "Quoted")]
    [InlineData(BlockTypes.Callout, """{"variant":"warning","spans":[{"text":"Careful","marks":[]}]}""", "Careful")]
    [InlineData(BlockTypes.Toggle, """{"spans":[{"text":"More info","marks":[]}]}""", "More info")]
    [InlineData(BlockTypes.BulletedList, """{"spans":[{"text":"Item","marks":[]}]}""", "Item")]
    [InlineData(BlockTypes.NumberedList, """{"start":3,"spans":[{"text":"Third","marks":[]}]}""", "Third")]
    [InlineData(BlockTypes.Todo, """{"checked":true,"spans":[{"text":"Done","marks":[]}]}""", "Done")]
    [InlineData(BlockTypes.Code, """{"code":"const x = 1;","language":"ts","caption":"demo.ts"}""", "const x = 1;")]
    [InlineData(BlockTypes.Divider, """{}""", "")]
    [InlineData(
        BlockTypes.Table,
        """{"alignments":["left","right"],"header":[[{"text":"A","marks":[]}],[{"text":"B","marks":[]}]],"rows":[[[{"text":"1","marks":[]}],[{"text":"2","marks":[]}]]]}""",
        "A\tB\n1\t2"
    )]
    [InlineData(BlockTypes.Image, """{"url":"https://example.com/a.png","alt":"Logo","caption":"Site logo"}""", "Site logo")]
    [InlineData(BlockTypes.Math, """{"expression":"E = mc^2"}""", "E = mc^2")]
    [InlineData(BlockTypes.Footnote, """{"identifier":"1","spans":[{"text":"See ref","marks":[]}]}""", "See ref")]
    public void TryNormalize_accepts_all_valid_block_types_and_extracts_plain_text(string type, string json, string expectedPlainText)
    {
        var ok = BlockPayloadSerializer.TryNormalize(type, ParseJson(json), out var normalized, out var error);

        Assert.True(ok, error?.Message);
        Assert.NotNull(normalized);
        Assert.Equal(expectedPlainText, normalized!.PlainText);
    }

    [Fact]
    public void TryNormalize_rejects_nul_in_plain_text()
    {
        var content = ParseJson("""{"spans":[{"text":"hello\u0000world"}]}""");

        var ok = BlockPayloadSerializer.TryNormalize(BlockTypes.Paragraph, content, out var normalized, out var error);

        Assert.False(ok);
        Assert.Null(normalized);
        Assert.NotNull(error);
        Assert.Equal(ErrorKind.Validation, error.Kind);
        Assert.Equal("block_payload_invalid", error.Code);
    }

    [Theory]
    [InlineData("""{"spans":[{"text":"hello"}],"ignored":"\u0000"}""", "hello")]
    [InlineData("""{"spans":[{"text":"hello\\u0000world"}]}""", @"hello\u0000world")]
    public void TryNormalize_allows_nul_in_ignored_fields_and_literal_escapes(string json, string expectedPlainText)
    {
        var ok = BlockPayloadSerializer.TryNormalize(BlockTypes.Paragraph, ParseJson(json), out var normalized, out var error);

        Assert.True(ok, error?.Message);
        Assert.Equal(expectedPlainText, normalized!.PlainText);
    }

    [Theory]
    [InlineData(BlockTypes.Heading, """{"level":7,"spans":[]}""")]
    [InlineData(BlockTypes.Heading, """{"level":0,"spans":[]}""")]
    [InlineData(BlockTypes.Callout, """{"variant":"unknown","spans":[]}""")]
    [InlineData(BlockTypes.NumberedList, """{"start":0,"spans":[]}""")]
    [InlineData(BlockTypes.Image, """{"url":"javascript:alert(1)"}""")]
    [InlineData(BlockTypes.Table, """{"alignments":["left","right"],"header":[[{"text":"OnlyOne","marks":[]}]],"rows":[]}""")]
    [InlineData(BlockTypes.Paragraph, """{"spans":[{"text":"Bad","marks":[{"kind":"link","href":"javascript:void(0)"}]}]}""")]
    [InlineData(BlockTypes.Footnote, """{"identifier":"bad id","spans":[]}""")]
    public void TryNormalize_rejects_invalid_payloads(string type, string json)
    {
        var ok = BlockPayloadSerializer.TryNormalize(type, ParseJson(json), out var normalized, out var error);

        Assert.False(ok);
        Assert.Null(normalized);
        Assert.NotNull(error);
    }

    [Fact]
    public void TryNormalize_omits_empty_marks_and_null_table_header_and_accepts_omitted_or_null_values()
    {
        var paraOk = BlockPayloadSerializer.TryNormalize(
            BlockTypes.Paragraph,
            ParseJson("""{"spans":[{"text":"Plain","marks":[]},{"text":"Also","marks":null},{"text":"Direct"}]}"""),
            out var para,
            out _
        );
        Assert.True(paraOk);
        Assert.DoesNotContain("marks", para!.ContentJson);

        var tableOk = BlockPayloadSerializer.TryNormalize(
            BlockTypes.Table,
            ParseJson("""{"alignments":["left"],"header":null,"rows":[[[{"text":"Cell","marks":[]}]]]}"""),
            out var table,
            out _
        );
        Assert.True(tableOk);
        Assert.DoesNotContain("header", table!.ContentJson);
        Assert.DoesNotContain("marks", table.ContentJson);
    }
}
