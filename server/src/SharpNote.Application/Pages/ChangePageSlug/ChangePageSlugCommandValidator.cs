using FluentValidation;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.ChangePageSlug;

public sealed class ChangePageSlugCommandValidator : AbstractValidator<ChangePageSlugCommand>
{
    public ChangePageSlugCommandValidator()
    {
        RuleFor(command => command.Slug)
            .NotEmpty()
            .Must(slug => PageSlug.IsValid(PageInput.NormalizeSlug(slug)))
            .WithMessage("The URL slug may only contain letters, digits and single dashes.");
    }
}
