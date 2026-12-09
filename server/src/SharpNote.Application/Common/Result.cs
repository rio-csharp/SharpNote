using System.Diagnostics.CodeAnalysis;
using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Common;

public class Result : IFailureResult<Result>
{
    protected Result(Error? error) => Error = error;

    public Error? Error { get; }

    [MemberNotNullWhen(false, nameof(Error))]
    public bool IsSuccess => Error is null;

    public static Result Success() => new(null);

    public static Result<T> Success<T>(T value) => new(value, null);

    public static Result Failure(Error error) => new(error);

    public static Result<T> Failure<T>(Error error) => new(default, error);

    public static implicit operator Result(Error error) => Failure(error);

    static Result IFailureResult<Result>.FromError(Error error) => Failure(error);
}
