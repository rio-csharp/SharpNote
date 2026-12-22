namespace SharpNote.Application.Common.Exceptions;

public sealed class UniqueConstraintViolationException(Exception innerException, string? constraintName = null)
    : Exception("A unique constraint was violated.", innerException)
{
    public string? ConstraintName { get; } = constraintName;
}
