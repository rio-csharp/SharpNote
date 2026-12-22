using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.ChangePageTitle;

public sealed class ChangePageTitleCommandValidator : AbstractValidator<ChangePageTitleCommand>
{
    public ChangePageTitleCommandValidator()
    {
        RuleFor(command => command.Title)
            .NoNulCharacters()
            .Must(title => !string.IsNullOrWhiteSpace(title) && Page.NormalizeTitle(title).Length <= Page.MaxTitleLength)
            .WithMessage($"The page title must be between 1 and {Page.MaxTitleLength} characters.");
    }
}
