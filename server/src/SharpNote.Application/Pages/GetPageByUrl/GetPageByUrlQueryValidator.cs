using FluentValidation;
using SharpNote.Application.Common;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Pages.GetPageByUrl;

public sealed class GetPageByUrlQueryValidator : AbstractValidator<GetPageByUrlQuery>
{
    public GetPageByUrlQueryValidator()
    {
        RuleFor(query => query.UserName).MaximumLength(User.MaxUserNameLength).NoNulCharacters();
        RuleFor(query => query.NotebookSlug).MaximumLength(NotebookSlug.MaxLength).NoNulCharacters();
        RuleFor(query => query.PageSlug).MaximumLength(PageSlug.MaxLength).NoNulCharacters();
    }
}
