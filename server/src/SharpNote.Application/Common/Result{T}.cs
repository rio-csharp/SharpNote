using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Common;

public sealed class Result<T> : Result
{
    internal Result(T? value, Error? error)
        : base(error) => Value = value;

    public T? Value { get; }
}
