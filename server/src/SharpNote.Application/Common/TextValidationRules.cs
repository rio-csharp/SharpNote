using FluentValidation;

namespace SharpNote.Application.Common;

internal static class TextValidationRules
{
    public static IRuleBuilderOptions<T, string?> NoNulCharacters<T>(this IRuleBuilder<T, string?> rule) =>
        rule.Must(value => value is null || !value.Contains('\0')).WithMessage("Must not contain NUL characters.");
}
