using System.Reflection;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using SharpNote.Application.Common;

namespace SharpNote.Application.Common.Behaviors;

public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private static readonly MethodInfo FailureFactory = typeof(Result)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method => method.Name == nameof(Result.Failure) && method.IsGenericMethodDefinition);

    public async Task<TResponse> Handle(
        TRequest request,
        RequestHandlerDelegate<TResponse> next,
        CancellationToken cancellationToken)
    {
        if (!validators.Any())
        {
            return await next(cancellationToken);
        }

        var context = new ValidationContext<TRequest>(request);
        var results = await Task.WhenAll(
            validators.Select(validator => validator.ValidateAsync(context, cancellationToken)));

        var failures = results.SelectMany(result => result.Errors).ToList();
        if (failures.Count != 0)
        {
            return CreateFailure(failures);
        }

        return await next(cancellationToken);
    }

    private static TResponse CreateFailure(IReadOnlyList<ValidationFailure> failures)
    {
        var responseType = typeof(TResponse);

        if (!responseType.IsGenericType || responseType.GetGenericTypeDefinition() != typeof(Result<>))
        {
            throw new InvalidOperationException(
                $"Validation failures can only be returned for Result<T> responses, but {responseType} was requested.");
        }

        var message = string.Join(
            "; ",
            failures.Select(failure => $"{failure.PropertyName}: {failure.ErrorMessage}"));

        return (TResponse)FailureFactory
            .MakeGenericMethod(responseType.GetGenericArguments()[0])
            .Invoke(null, [Error.Validation("validation_error", message)])!;
    }
}
