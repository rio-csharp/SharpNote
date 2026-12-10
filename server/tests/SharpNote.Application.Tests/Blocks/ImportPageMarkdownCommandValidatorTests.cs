using SharpNote.Application.Blocks.ImportPageMarkdown;

namespace SharpNote.Application.Tests.Blocks;

public class ImportPageMarkdownCommandValidatorTests
{
    [Fact]
    public void Markdown_with_nul_is_rejected()
    {
        var validator = new ImportPageMarkdownCommandValidator();
        var result = validator.Validate(new ImportPageMarkdownCommand(Guid.NewGuid(), "# Hello\0world"));

        Assert.Equal(nameof(ImportPageMarkdownCommand.Markdown), Assert.Single(result.Errors).PropertyName);
    }
}
