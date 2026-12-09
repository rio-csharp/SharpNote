using SharpNote.Application.Common.Errors;

namespace SharpNote.Application.Common;

public interface IFailureResult<out TSelf>
    where TSelf : IFailureResult<TSelf>
{
    static abstract TSelf FromError(Error error);
}
