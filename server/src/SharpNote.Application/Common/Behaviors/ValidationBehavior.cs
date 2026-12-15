using FluentValidation;
using FluentValidation.Results;
using SharpNote.Application.Common.Errors;
using SharpNote.Application.Common.Messaging;

namespace SharpNote.Application.Common.Behaviors;

public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
    where TResponse : IFailureResult<TResponse>
{
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken cancellationToken)
    {
        if (!validators.Any())
        {
            return await next(cancellationToken);
        }

        var context = new ValidationContext<TRequest>(request);
        var results = await Task.WhenAll(validators.Select(validator => validator.ValidateAsync(context, cancellationToken)));

        var failures = results.SelectMany(result => result.Errors).ToList();
        if (failures.Count != 0)
        {
            return TResponse.FromError(ToError(failures));
        }

        return await next(cancellationToken);
    }

    private static Error ToError(IReadOnlyList<ValidationFailure> failures)
    {
        if (failures.Count == 1 && !string.IsNullOrEmpty(failures[0].ErrorCode) && failures[0].ErrorCode.Contains('_'))
        {
            return Error.Validation(failures[0].ErrorCode, failures[0].ErrorMessage);
        }

        return Error.Validation(
            "validation_error",
            string.Join("; ", failures.Select(failure => $"{failure.PropertyName}: {failure.ErrorMessage}"))
        );
    }
}
