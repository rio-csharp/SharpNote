using FluentValidation;
using SharpNote.Application.Common;

namespace SharpNote.Application.Search;

public sealed class SearchNotesQueryValidator : AbstractValidator<SearchNotesQuery>
{
    public SearchNotesQueryValidator()
    {
        RuleFor(query => query.Query)
            .NoNulCharacters()
            .Must(value => !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= SearchNotesQuery.MaxQueryLength)
            .WithMessage($"Search query must be between 1 and {SearchNotesQuery.MaxQueryLength} characters.");

        RuleFor(query => query.Limit).GreaterThanOrEqualTo(1).LessThanOrEqualTo(SearchNotesQuery.MaxLimit);
    }
}
