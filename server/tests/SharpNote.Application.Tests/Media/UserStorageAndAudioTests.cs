using System.Text.Json;
using SharpNote.Application.Blocks.Markdown;
using SharpNote.Application.Blocks.Payloads;
using SharpNote.Domain.Blocks;

namespace SharpNote.Application.Tests.Media;

public sealed class UserStorageAndAudioTests
{
    [Fact]
    public void Audio_block_and_pronunciation_marks_serialize_and_export_to_markdown()
    {
        var pageId = Guid.NewGuid();

        using var audioDoc = JsonDocument.Parse(
            """{"url":"/api/media/11111111-1111-1111-1111-111111111111","title":"Lesson 1","subtitleUrl":"/api/media/22222222-2222-2222-2222-222222222222"}"""
        );
        Assert.True(BlockPayloadSerializer.TryNormalize(BlockTypes.Audio, audioDoc.RootElement, out var audioNorm, out _));

        using var paraDoc = JsonDocument.Parse(
            """{"spans":[{"text":"ephemeral","marks":[{"kind":"pronunciation"}]},{"text":" "},{"text":"🔊","marks":[{"kind":"audioButton","href":"/api/media/33333333-3333-3333-3333-333333333333"}]}]}"""
        );
        Assert.True(BlockPayloadSerializer.TryNormalize(BlockTypes.Paragraph, paraDoc.RootElement, out var paraNorm, out _));

        var blocks = new[]
        {
            Block.Create(pageId, null, BlockTypes.Audio, audioNorm!.ContentJson, audioNorm.PlainText, "a0"),
            Block.Create(pageId, null, BlockTypes.Paragraph, paraNorm!.ContentJson, paraNorm.PlainText, "a1"),
        };

        var markdown = MarkdownBlockExporter.Export(blocks);
        Assert.Contains("[Lesson 1](/api/media/11111111-1111-1111-1111-111111111111)", markdown);
        Assert.Contains("ephemeral [🔊](/api/media/33333333-3333-3333-3333-333333333333)", markdown);
    }
}
