using FluentValidation;
using SharpNote.Application.Common;

namespace SharpNote.Application.Pages.GetPageByUrl;

public sealed class GetPageByUrlQueryValidator : AbstractValidator<GetPageByUrlQuery>
{
    public GetPageByUrlQueryValidator()
    {
        RuleFor(query => query.UserName).NoNulCharacters();
        RuleFor(query => query.NotebookSlug).NoNulCharacters();
        RuleFor(query => query.PageSlug).NoNulCharacters();
    }
}
