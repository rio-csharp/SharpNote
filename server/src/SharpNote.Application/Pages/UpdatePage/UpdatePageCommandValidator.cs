using FluentValidation;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.UpdatePage;

public sealed class UpdatePageCommandValidator : AbstractValidator<UpdatePageCommand>
{
    public UpdatePageCommandValidator()
    {
        RuleFor(command => command.Title)
            .NotEmpty()
            .Must(title => !string.IsNullOrWhiteSpace(title) && PageInput.NormalizeTitle(title).Length <= Page.MaxTitleLength)
            .WithMessage($"Title must be at most {Page.MaxTitleLength} characters.");
    }
}
