using Microsoft.EntityFrameworkCore;
using Npgsql;
using SharpNote.Application.Common.Exceptions;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class PostgreSqlDbExceptionTranslator : IDbExceptionTranslator
{
    public Exception? Translate(Exception exception) =>
        exception switch
        {
            DbUpdateConcurrencyException => new ConcurrencyConflictException(exception),
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg } =>
                new UniqueConstraintViolationException(exception, pg.ConstraintName),
            _ => null,
        };
}
