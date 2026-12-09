using System.Collections.Concurrent;
using System.Linq.Expressions;
using System.Reflection;
using FluentValidation;
using FluentValidation.Results;
using MediatR;
using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Common.Behaviors;

public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse>
    where TRequest : notnull
{
    private static readonly MethodInfo FailureFactory = typeof(Result)
        .GetMethods(BindingFlags.Public | BindingFlags.Static)
        .Single(method => method.Name == nameof(Result.Failure) && method.IsGenericMethodDefinition);

    private static readonly ConcurrentDictionary<Type, Func<Error, TResponse>> FailureFactories = new();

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
            return CreateFailure(ToError(failures));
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

    private static TResponse CreateFailure(Error error)
    {
        var responseType = typeof(TResponse);

        if (responseType == typeof(Result))
        {
            return (TResponse)(object)Result.Failure(error);
        }

        if (!responseType.IsGenericType || responseType.GetGenericTypeDefinition() != typeof(Result<>))
        {
            throw new InvalidOperationException(
                $"Validation failures can only be returned for Result responses, but {responseType} was requested."
            );
        }

        var factory = FailureFactories.GetOrAdd(responseType, static type =>
        {
            var errorParam = Expression.Parameter(typeof(Error), "error");
            var call = Expression.Call(FailureFactory.MakeGenericMethod(type.GetGenericArguments()[0]), errorParam);
            return Expression.Lambda<Func<Error, TResponse>>(call, errorParam).Compile();
        });

        return factory(error);
    }
}
