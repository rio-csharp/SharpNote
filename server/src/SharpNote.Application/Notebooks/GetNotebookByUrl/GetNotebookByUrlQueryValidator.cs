using FluentValidation;
using SharpNote.Application.Notebooks.VerifyNotebookAccessCode;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetNotebookByUrl;

public sealed class GetNotebookByUrlQueryValidator : AbstractValidator<GetNotebookByUrlQuery>
{
    public GetNotebookByUrlQueryValidator()
    {
        RuleFor(query => query.UserName)
            .NotEmpty()
            .MaximumLength(User.MaxUserNameLength);

        RuleFor(query => query.Slug)
            .NotEmpty()
            .MaximumLength(NotebookSlug.MaxLength);

        RuleFor(query => query.Code)
            .MaximumLength(VerifyNotebookAccessCodeCommandValidator.MaxCodeLength)
            .When(query => query.Code is not null);
    }
}
