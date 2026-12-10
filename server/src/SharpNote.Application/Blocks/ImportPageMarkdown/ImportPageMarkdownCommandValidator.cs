using FluentValidation;
using SharpNote.Application.Common;

namespace SharpNote.Application.Blocks.ImportPageMarkdown;

public sealed class ImportPageMarkdownCommandValidator : AbstractValidator<ImportPageMarkdownCommand>
{
    public const int MaxMarkdownLength = 1_000_000;

    public ImportPageMarkdownCommandValidator()
    {
        RuleFor(command => command.PageId).NotEmpty();

        RuleFor(command => command.Markdown).NotNull().MaximumLength(MaxMarkdownLength).NoNulCharacters();

        RuleFor(command => command.Mode)
            .NotEmpty()
            .Must(mode => mode is MarkdownImportModes.Replace or MarkdownImportModes.Append)
            .WithMessage("Import mode must be either 'replace' or 'append'.");
    }
}
