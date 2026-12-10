using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Notebooks.GetPublicNotebook;

public sealed class GetPublicNotebookQueryValidator : AbstractValidator<GetPublicNotebookQuery>
{
    public GetPublicNotebookQueryValidator()
    {
        RuleFor(query => query.UserName).NotEmpty().MaximumLength(User.MaxUserNameLength).NoNulCharacters();

        RuleFor(query => query.Slug).NotEmpty().MaximumLength(NotebookSlug.MaxLength).NoNulCharacters();
    }
}
