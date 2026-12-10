using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.CreatePage;

public sealed class CreatePageCommandValidator : AbstractValidator<CreatePageCommand>
{
    public CreatePageCommandValidator()
    {
        RuleFor(command => command.Title)
            .NotEmpty()
            .NoNulCharacters()
            .Must(title => !string.IsNullOrWhiteSpace(title) && PageInput.NormalizeTitle(title).Length <= Page.MaxTitleLength)
            .WithMessage($"Title must be at most {Page.MaxTitleLength} characters.");

        RuleFor(command => command.Kind)
            .Must(kind => kind is null || PageKindNames.TryParse(kind, out _))
            .WithErrorCode(PageErrors.InvalidKind.Code)
            .WithMessage(PageErrors.InvalidKind.Message);

        RuleFor(command => command.Slug)
            .Must(slug => slug is null || PageSlug.IsValid(PageInput.NormalizeSlug(slug)))
            .WithMessage("The URL slug may only contain letters, digits and single dashes.");
    }
}
