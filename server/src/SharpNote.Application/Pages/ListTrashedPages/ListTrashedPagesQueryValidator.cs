using FluentValidation;
using SharpNote.Application.Common;

namespace SharpNote.Application.Pages.ListTrashedPages;

public sealed class ListTrashedPagesQueryValidator : AbstractValidator<ListTrashedPagesQuery>
{
    public ListTrashedPagesQueryValidator()
    {
        RuleFor(query => query.Page).GreaterThanOrEqualTo(1).LessThanOrEqualTo(Paging.MaxPage);

        RuleFor(query => query.PageSize).GreaterThanOrEqualTo(1).LessThanOrEqualTo(Paging.MaxPageSize);
    }
}
