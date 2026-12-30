using SharpNote.Application.Blocks;
using SharpNote.Application.Blocks.Markdown;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Application.Blocks.Shared;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Tests.Blocks;

public class MarkdownBlockRoundTripTests
{
    [Theory]
    [InlineData("> > nested")]
    [InlineData("- - nested")]
    [InlineData("<details><summary>title</summary>nested</details>")]
    public void Importer_rejects_children_beyond_the_depth_limit_instead_of_flattening_them(string child)
    {
        var prefix = string.Concat(Enumerable.Repeat("> ", Block.MaxDepth - 1));
        Assert.True(MarkdownBlockImporter.Parse(prefix + "> text").IsSuccess);
        var result = MarkdownBlockImporter.Parse(prefix + child);
        Assert.Equal(BlockErrors.MaxDepthExceeded, result.Error);
    }

    [Fact]
    public void Importer_parses_full_gfm_math_alerts_toggle_footnotes_and_raw_html_as_code()
    {
        const string markdown = """
            # Title 1

            ###### Title 6

            Hello **bold**, *italic*, ~~strike~~, `code`, <u>under</u>, <kbd>Ctrl</kbd>, H~2~O, x^2^, $a+b$, [link](https://example.com), and ref[^note1].

            > [!WARNING]
            > Watch out!

            <details>
            <summary>Expandable</summary>

            Inside toggle

            </details>

            <div class="raw">Raw HTML</div>

            3. Third item
               - [x] Nested done task
               - [ ] Nested open task

            ```ts title="sample.ts"
            const n = 42;
            ```

            $$
            \int_0^1 x^2 dx
            $$

            | Name | Score |
            | :--- | ---: |
            | Alice | 100 |

            ![Banner](https://example.com/banner.png "Hero")

            ---

            [^note1]: Footnote body text.
            """;

        var parsedResult = MarkdownBlockImporter.Parse(markdown);
        Assert.True(parsedResult.IsSuccess);
        var parsed = parsedResult.Value!;

        Assert.Contains(parsed, b => b.Type == BlockTypes.Heading && b.PlainText == "Title 1");
        Assert.Contains(parsed, b => b.Type == BlockTypes.Heading && b.PlainText == "Title 6");
        Assert.Contains(parsed, b => b.Type == BlockTypes.Callout && b.PlainText == "Watch out!");

        var toggle = Assert.Single(parsed, b => b.Type == BlockTypes.Toggle);
        Assert.Equal("Expandable", toggle.PlainText);
        Assert.Single(toggle.Children);
        Assert.Equal("Inside toggle", toggle.Children[0].PlainText);

        var htmlCode = Assert.Single(parsed, b =>
            b.Type == BlockTypes.Code && ((CodePayload)BlockPayloadSerializer.Deserialize(b.Type, b.ContentJson)).Language == "html"
        );
        Assert.Contains("<div class=\"raw\">Raw HTML</div>", htmlCode.PlainText);

        var numbered = Assert.Single(parsed, b => b.Type == BlockTypes.NumberedList);
        var numberedPayload = (NumberedListPayload)BlockPayloadSerializer.Deserialize(numbered.Type, numbered.ContentJson);
        Assert.Equal(3, numberedPayload.Start);
        Assert.Equal(2, numbered.Children.Count);
        Assert.All(numbered.Children, child => Assert.Equal(BlockTypes.Todo, child.Type));

        var tsCode = Assert.Single(parsed, b =>
            b.Type == BlockTypes.Code && ((CodePayload)BlockPayloadSerializer.Deserialize(b.Type, b.ContentJson)).Language == "ts"
        );
        Assert.Equal("sample.ts", ((CodePayload)BlockPayloadSerializer.Deserialize(tsCode.Type, tsCode.ContentJson)).Caption);

        Assert.Contains(parsed, b => b.Type == BlockTypes.Math && b.PlainText.Contains(@"\int_0^1"));
        Assert.Contains(parsed, b => b.Type == BlockTypes.Table && b.PlainText.Contains("Alice\t100"));
        Assert.Contains(parsed, b => b.Type == BlockTypes.Image && b.PlainText == "Hero");
        Assert.Contains(parsed, b => b.Type == BlockTypes.Divider);

        var footnote = Assert.Single(parsed, b => b.Type == BlockTypes.Footnote);
        var footnotePayload = (FootnotePayload)BlockPayloadSerializer.Deserialize(footnote.Type, footnote.ContentJson);
        Assert.Equal("note1", footnotePayload.Identifier);
        Assert.Equal("Footnote body text.", footnote.PlainText);

        var blocks = Materialize(parsed);
        var exported = MarkdownBlockExporter.Export(blocks);

        Assert.Contains("# Title 1", exported);
        Assert.Contains("###### Title 6", exported);
        Assert.Contains("> [!WARNING]", exported);
        Assert.Contains("<details>", exported);
        Assert.Contains("<summary>Expandable</summary>", exported);
        Assert.Contains("```html", exported);
        Assert.Contains("3. Third item", exported);
        Assert.Contains("- [x] Nested done task", exported);
        Assert.Contains("```ts title=\"sample.ts\"", exported);
        Assert.Contains("$$", exported);
        Assert.Contains("[^note1]: Footnote body text.", exported);
    }

    [Fact]
    public void Export_and_reimport_preserves_literal_markdown_characters_in_plain_text()
    {
        var pageId = Guid.CreateVersion7();
        var literalTexts = new[]
        {
            "**draft** and *not italic* and ~~not strike~~ and `not code`",
            "[not a link](https://example.com) and $a+b$ and <div>literal</div>",
            "# not a heading",
            "1. not a list",
            "- not a bullet",
            "literal &amp; text",
            "www.example.com",
            "literal\n===",
            "| a | b |\n| --- | --- |",
        };

        var keys = SortKeys.EvenlySpaced(literalTexts.Length);
        var sourceBlocks = literalTexts
            .Select(
                (text, index) =>
                {
                    var normalized = BlockPayloadSerializer.Serialize(
                        BlockTypes.Paragraph,
                        new ParagraphPayload(Spans.FromPlainText(text))
                    );
                    return Block.Create(pageId, null, BlockTypes.Paragraph, normalized.ContentJson, normalized.PlainText, keys[index]);
                }
            )
            .ToList();

        var exported = MarkdownBlockExporter.Export(sourceBlocks);
        var reimportedResult = MarkdownBlockImporter.Parse(exported);

        Assert.True(reimportedResult.IsSuccess);
        var reimported = reimportedResult.Value!;
        Assert.Equal(literalTexts.Length, reimported.Count);

        for (var i = 0; i < literalTexts.Length; i++)
        {
            Assert.Equal(BlockTypes.Paragraph, reimported[i].Type);
            var payload = (ParagraphPayload)BlockPayloadSerializer.Deserialize(reimported[i].Type, reimported[i].ContentJson);
            Assert.Equal(literalTexts[i], payload.Spans.ToPlainText());
            Assert.All(payload.Spans.Items, span => Assert.Empty(span.Marks));
        }

        var quotePayload = BlockPayloadSerializer.Serialize(BlockTypes.Quote, new QuotePayload(Spans.FromPlainText("# plain quote")));
        var quoteBlock = Block.Create(pageId, null, BlockTypes.Quote, quotePayload.ContentJson, quotePayload.PlainText, SortKeys.First());
        var exportedQuote = MarkdownBlockExporter.Export([quoteBlock]);
        var reimportedQuote = MarkdownBlockImporter.Parse(exportedQuote);
        Assert.True(reimportedQuote.IsSuccess);
        var singleQuote = Assert.Single(reimportedQuote.Value!);
        Assert.Equal(BlockTypes.Quote, singleQuote.Type);
        Assert.Equal("# plain quote", singleQuote.PlainText);
        Assert.Empty(singleQuote.Children);
    }

    [Fact]
    public void Quoted_paragraphs_preserve_wrapped_lines_through_export_and_reimport()
    {
        const string markdown = "> **引用第一行\n> 引用第二行**\n>\n> 引用第三行\n> 引用第四行\n\n普通第一行\n普通第二行";

        var parsed = MarkdownBlockImporter.Parse(markdown);
        Assert.True(parsed.IsSuccess);
        var quote = parsed.Value![0];
        Assert.Equal(BlockTypes.Quote, quote.Type);
        Assert.Equal("引用第一行\n引用第二行", quote.PlainText);
        Assert.Equal("引用第三行\n引用第四行", Assert.Single(quote.Children).PlainText);
        Assert.Equal("普通第一行 普通第二行", parsed.Value[1].PlainText);

        var exported = MarkdownBlockExporter.Export(Materialize(parsed.Value));
        Assert.Contains("> **引用第一行  \n> 引用第二行**", exported);
        Assert.Contains("> 引用第三行  \n> 引用第四行", exported);
        var reimported = MarkdownBlockImporter.Parse(exported);
        Assert.True(reimported.IsSuccess);
        Assert.Equal(quote.ContentJson, reimported.Value![0].ContentJson);
        Assert.Equal(quote.Children[0].ContentJson, Assert.Single(reimported.Value[0].Children).ContentJson);
    }

    [Fact]
    public void Importer_rejects_oversized_single_block_and_oversized_tables()
    {
        var hugeCode = "```txt\n" + new string('a', Block.MaxContentJsonLength + 1024) + "\n```";
        var oversizedResult = MarkdownBlockImporter.Parse(hugeCode);
        Assert.False(oversizedResult.IsSuccess);
        Assert.Equal("block_payload_invalid", oversizedResult.Error!.Code);

        var colCount = BlockPayloadSerializer.MaxTableColumns + 1;
        var wideHeader = "| " + string.Join(" | ", Enumerable.Range(1, colCount).Select(i => $"C{i}")) + " |";
        var wideSep = "| " + string.Join(" | ", Enumerable.Repeat("---", colCount)) + " |";
        var wideRow = "| " + string.Join(" | ", Enumerable.Repeat("x", colCount)) + " |";
        var wideTableResult = MarkdownBlockImporter.Parse($"{wideHeader}\n{wideSep}\n{wideRow}");
        Assert.False(wideTableResult.IsSuccess);
        Assert.Equal("block_payload_invalid", wideTableResult.Error!.Code);

        var tallLines = new List<string> { "| A |", "| --- |" };
        for (var i = 0; i < BlockPayloadSerializer.MaxTableRows + 1; i++)
        {
            tallLines.Add($"| {i} |");
        }
        var tallTableResult = MarkdownBlockImporter.Parse(string.Join('\n', tallLines));
        Assert.False(tallTableResult.IsSuccess);
        Assert.Equal("block_payload_invalid", tallTableResult.Error!.Code);
    }

    [Fact]
    public void Importer_handles_mixed_html_closing_tags_and_html_entities_without_crashing()
    {
        const string markdown = "x^2</sup>^ and H~2</sub>~ and R&amp;D and &#169;";
        var parsedResult = MarkdownBlockImporter.Parse(markdown);

        Assert.True(parsedResult.IsSuccess);
        var paragraph = Assert.Single(parsedResult.Value!);
        Assert.Contains("R&D and ©", paragraph.PlainText);
    }

    [Fact]
    public void Export_and_reimport_preserves_nested_todos_nested_toggles_and_restarted_ordered_lists()
    {
        var pageId = Guid.CreateVersion7();
        var todoParent = MakeBlock(pageId, null, BlockTypes.Todo, new TodoPayload(true, Spans.FromPlainText("Parent task")), "a");
        var todoChildParagraph = MakeBlock(
            pageId,
            todoParent.Id,
            BlockTypes.Paragraph,
            new ParagraphPayload(Spans.FromPlainText("Child detail")),
            "a"
        );
        var todoChildSubtask = MakeBlock(
            pageId,
            todoParent.Id,
            BlockTypes.Todo,
            new TodoPayload(false, Spans.FromPlainText("Subtask")),
            "b"
        );

        var outerToggle = MakeBlock(pageId, null, BlockTypes.Toggle, new TogglePayload(Spans.FromPlainText("Outer")), "b");
        var innerToggle = MakeBlock(pageId, outerToggle.Id, BlockTypes.Toggle, new TogglePayload(Spans.FromPlainText("Inner")), "a");
        var innerLeaf = MakeBlock(
            pageId,
            innerToggle.Id,
            BlockTypes.Paragraph,
            new ParagraphPayload(Spans.FromPlainText("Deep body")),
            "a"
        );

        var ordered1 = MakeBlock(
            pageId,
            null,
            BlockTypes.NumberedList,
            new NumberedListPayload(Spans.FromPlainText("Start 3"), Start: 3),
            "c"
        );
        var ordered2 = MakeBlock(
            pageId,
            null,
            BlockTypes.NumberedList,
            new NumberedListPayload(Spans.FromPlainText("Restart 9"), Start: 9),
            "d"
        );

        var exported = MarkdownBlockExporter.Export([
            todoParent,
            todoChildParagraph,
            todoChildSubtask,
            outerToggle,
            innerToggle,
            innerLeaf,
            ordered1,
            ordered2,
        ]);

        var reimportedResult = MarkdownBlockImporter.Parse(exported);
        Assert.True(reimportedResult.IsSuccess);
        var roots = reimportedResult.Value!;

        var reTodo = Assert.Single(roots, b => b.Type == BlockTypes.Todo);
        Assert.Equal("Parent task", reTodo.PlainText);
        Assert.Equal(2, reTodo.Children.Count);
        Assert.Equal(BlockTypes.Paragraph, reTodo.Children[0].Type);
        Assert.Equal("Child detail", reTodo.Children[0].PlainText);
        Assert.Equal(BlockTypes.Todo, reTodo.Children[1].Type);
        Assert.Equal("Subtask", reTodo.Children[1].PlainText);

        var reOuter = Assert.Single(roots, b => b.Type == BlockTypes.Toggle);
        Assert.Equal("Outer", reOuter.PlainText);
        var reInner = Assert.Single(reOuter.Children);
        Assert.Equal(BlockTypes.Toggle, reInner.Type);
        Assert.Equal("Inner", reInner.PlainText);
        Assert.Equal("Deep body", Assert.Single(reInner.Children).PlainText);

        var reOrdered = roots.Where(b => b.Type == BlockTypes.NumberedList).ToList();
        Assert.Equal(2, reOrdered.Count);
        Assert.Equal(3, ((NumberedListPayload)BlockPayloadSerializer.Deserialize(reOrdered[0].Type, reOrdered[0].ContentJson)).Start);
        Assert.Equal(9, ((NumberedListPayload)BlockPayloadSerializer.Deserialize(reOrdered[1].Type, reOrdered[1].ContentJson)).Start);
    }

    [Fact]
    public void Export_and_reimport_preserves_headings_edge_space_marks_urls_code_caption_math_and_table_cells()
    {
        var pageId = Guid.CreateVersion7();
        var blocks = new List<Block>
        {
            MakeBlock(pageId, null, BlockTypes.Heading, new HeadingPayload(2, Spans.FromPlainText("Line1\nLine2 ###")), "a"),
            MakeBlock(
                pageId,
                null,
                BlockTypes.Paragraph,
                new ParagraphPayload(
                    Spans.Create([
                        new TextSpan(" bold ", [Mark.Bold]),
                        new TextSpan(" italic ", [Mark.Italic]),
                        new TextSpan(" strike ", [Mark.Strike]),
                        new TextSpan("link", [Mark.CreateLink("https://example.com/a)b")]),
                    ])
                ),
                "b"
            ),
            MakeBlock(pageId, null, BlockTypes.Paragraph, new ParagraphPayload(Spans.FromPlainText("first\n\nsecond")), "c"),
            MakeBlock(pageId, null, BlockTypes.Image, new ImagePayload("https://example.com/img)1.png", "Alt", "Cap"), "d"),
            MakeBlock(pageId, null, BlockTypes.Code, new CodePayload("code", "txt", "say \"hi\""), "e"),
            MakeBlock(pageId, null, BlockTypes.Math, new MathPayload("a = 1\n$$\nb = 2"), "f"),
            MakeBlock(
                pageId,
                null,
                BlockTypes.Table,
                new TablePayload(
                    [TableColumnAlignment.None],
                    [Spans.FromPlainText("Col")],
                    [
                        [Spans.Create([new TextSpan("a\nb", []), new TextSpan("x|y", [Mark.Code])])],
                    ]
                ),
                "g"
            ),
        };

        var exported = MarkdownBlockExporter.Export(blocks);
        var reimportedResult = MarkdownBlockImporter.Parse(exported);
        Assert.True(reimportedResult.IsSuccess);
        var re = reimportedResult.Value!;

        Assert.Equal(blocks.Count, re.Count);
        Assert.Equal(BlockTypes.Heading, re[0].Type);
        Assert.Equal("Line1\nLine2 ###", re[0].PlainText);

        var pMarks = (ParagraphPayload)BlockPayloadSerializer.Deserialize(re[1].Type, re[1].ContentJson);
        Assert.Contains(pMarks.Spans.Items, s => s.Text == " bold " && s.Marks.Contains(Mark.Bold));
        Assert.Contains(pMarks.Spans.Items, s => s.Text == " italic " && s.Marks.Contains(Mark.Italic));
        Assert.Contains(pMarks.Spans.Items, s => s.Text == " strike " && s.Marks.Contains(Mark.Strike));
        Assert.Contains(pMarks.Spans.Items, s => s.Marks.Any(m => m.Href == "https://example.com/a)b"));

        Assert.Equal(BlockTypes.Paragraph, re[2].Type);
        Assert.Equal("first\n\nsecond", re[2].PlainText);

        Assert.Equal(BlockTypes.Image, re[3].Type);
        var reImg = (ImagePayload)BlockPayloadSerializer.Deserialize(re[3].Type, re[3].ContentJson);
        Assert.Equal("https://example.com/img)1.png", reImg.Url);

        Assert.Equal(BlockTypes.Code, re[4].Type);
        var reCode = (CodePayload)BlockPayloadSerializer.Deserialize(re[4].Type, re[4].ContentJson);
        Assert.Equal("say \"hi\"", reCode.Caption);

        Assert.Equal(BlockTypes.Math, re[5].Type);
        Assert.Equal("a = 1\n$$\nb = 2", re[5].PlainText);

        Assert.Equal(BlockTypes.Table, re[6].Type);
        var reTable = (TablePayload)BlockPayloadSerializer.Deserialize(re[6].Type, re[6].ContentJson);
        Assert.Equal("a\nbx|y", reTable.Rows[0][0].ToPlainText());
    }

    private static Block MakeBlock(Guid pageId, Guid? parentId, string type, object payload, string sortKey)
    {
        var normalized = BlockPayloadSerializer.Serialize(type, payload);
        return Block.Create(pageId, parentId, type, normalized.ContentJson, normalized.PlainText, sortKey);
    }

    [Fact]
    public void Export_and_reimport_preserves_empty_language_caption_and_multiline_caption()
    {
        var pageId = Guid.CreateVersion7();
        var cases = new (string Language, string Caption)[]
        {
            ("", "hello"),
            ("", "hello world"),
            ("cs", "hello world"),
            ("cs", @"C:\temp\file"),
            ("", @"C:\temp\file"),
            ("cs", @"a\nb"),
            ("cs", "hello\nthere"),
            ("", "use `a` here"),
        };

        var keys = SortKeys.EvenlySpaced(cases.Length);
        var blocks = cases
            .Select((c, i) => MakeBlock(pageId, null, BlockTypes.Code, new CodePayload("data", c.Language, c.Caption), keys[i]))
            .ToList();

        var exported = MarkdownBlockExporter.Export(blocks);
        var parsed = MarkdownBlockImporter.Parse(exported);
        Assert.True(parsed.IsSuccess);
        Assert.Equal(cases.Length, parsed.Value!.Count);

        for (var i = 0; i < cases.Length; i++)
        {
            var payload = (CodePayload)BlockPayloadSerializer.Deserialize(parsed.Value[i].Type, parsed.Value[i].ContentJson);
            Assert.Equal(cases[i].Language, payload.Language);
            Assert.Equal(cases[i].Caption, payload.Caption);
            Assert.Equal("data", payload.Code);
        }
    }

    private static List<Block> Materialize(IReadOnlyList<ImportedBlock> nodes, Guid? parentId = null)
    {
        var pageId = Guid.CreateVersion7();
        var list = new List<Block>();
        var keys = SortKeys.EvenlySpaced(nodes.Count);
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var block = Block.Create(pageId, parentId, node.Type, node.ContentJson, node.PlainText, keys[i]);
            list.Add(block);
            if (node.Children.Count > 0)
            {
                list.AddRange(Materialize(node.Children, block.Id));
            }
        }
        return list;
    }
}
