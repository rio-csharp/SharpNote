using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Common;

public sealed class Result<T> : Result, IFailureResult<Result<T>>
{
    internal Result(T? value, Error? error)
        : base(error) => Value = value;

    public T? Value { get; }

    static Result<T> IFailureResult<Result<T>>.FromError(Error error) => Failure<T>(error);
}
