using FluentValidation;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetNotebookByUrl;

public sealed class GetNotebookByUrlQueryValidator : AbstractValidator<GetNotebookByUrlQuery>
{
    public GetNotebookByUrlQueryValidator()
    {
        RuleFor(query => query.UserName).NotEmpty().MaximumLength(User.MaxUserNameLength);

        RuleFor(query => query.Slug).NotEmpty().MaximumLength(NotebookSlug.MaxLength);

        RuleFor(query => query.Code).MaximumLength(NotebookInput.MaxAccessCodeLength).When(query => query.Code is not null);
    }
}
