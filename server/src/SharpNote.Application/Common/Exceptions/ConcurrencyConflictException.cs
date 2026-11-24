namespace SharpNote.Application.Common.Exceptions;

public sealed class ConcurrencyConflictException(Exception innerException)
    : Exception("The resource was changed by another request.", innerException);
