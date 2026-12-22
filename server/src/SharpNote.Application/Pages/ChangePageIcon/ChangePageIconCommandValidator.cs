using FluentValidation;
using SharpNote.Domain.Primitives;

namespace SharpNote.Application.Pages.ChangePageIcon;

public sealed class ChangePageIconCommandValidator : AbstractValidator<ChangePageIconCommand>
{
    public ChangePageIconCommandValidator()
    {
        RuleFor(command => command.Icon)
            .Must(EmojiIcon.IsValid)
            .WithErrorCode(PageErrors.InvalidIcon.Code)
            .WithMessage(PageErrors.InvalidIcon.Message);
    }
}
