namespace SharpNote.Application.Common.Exceptions;

public sealed class UniqueConstraintViolationException(Exception innerException)
    : Exception("A unique constraint was violated.", innerException);
