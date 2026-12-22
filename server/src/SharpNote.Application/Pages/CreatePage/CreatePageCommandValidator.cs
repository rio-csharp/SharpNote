using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Pages.CreatePage;

public sealed class CreatePageCommandValidator : AbstractValidator<CreatePageCommand>
{
    public CreatePageCommandValidator()
    {
        RuleFor(command => command.Title)
            .NoNulCharacters()
            .Must(title => !string.IsNullOrWhiteSpace(title) && Page.NormalizeTitle(title).Length <= Page.MaxTitleLength)
            .WithMessage($"The page title must be between 1 and {Page.MaxTitleLength} characters.");

        RuleFor(command => command.Icon)
            .Must(EmojiIcon.IsValid)
            .WithErrorCode(PageErrors.InvalidIcon.Code)
            .WithMessage(PageErrors.InvalidIcon.Message);

        RuleFor(command => command.Slug)
            .Must(slug => string.IsNullOrWhiteSpace(slug) || PageSlug.IsValid(PageSlug.Normalize(slug)))
            .WithMessage($"The page slug must be at most {PageSlug.MaxLength} lowercase letters, digits and single dashes.");
    }
}
