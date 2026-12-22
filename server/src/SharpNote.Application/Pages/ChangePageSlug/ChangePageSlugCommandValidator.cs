using FluentValidation;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.ChangePageSlug;

public sealed class ChangePageSlugCommandValidator : AbstractValidator<ChangePageSlugCommand>
{
    public ChangePageSlugCommandValidator()
    {
        RuleFor(command => command.Slug)
            .Must(slug => PageSlug.IsValid(PageSlug.Normalize(slug)))
            .WithMessage($"The page slug must be at most {PageSlug.MaxLength} lowercase letters, digits and single dashes.");
    }
}
