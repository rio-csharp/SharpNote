using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Common;

public sealed class Result<T> : Result, IFailureResult<Result<T>>
{
    internal Result(T? value, Error? error)
        : base(error) => Value = value;

    public T? Value { get; }

    public static implicit operator Result<T>(Error error) => Failure<T>(error);

    static Result<T> IFailureResult<Result<T>>.FromError(Error error) => Failure<T>(error);
}
