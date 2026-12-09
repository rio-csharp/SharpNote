using FluentValidation;

namespace SharpNote.Application.Pages.ListTrashedPages;

public sealed class ListTrashedPagesQueryValidator : AbstractValidator<ListTrashedPagesQuery>
{
    public ListTrashedPagesQueryValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).LessThanOrEqualTo(PagePaging.MaxPage);

        RuleFor(query => query.PageSize).GreaterThanOrEqualTo(1).LessThanOrEqualTo(PagePaging.MaxPageSize);
    }
}
