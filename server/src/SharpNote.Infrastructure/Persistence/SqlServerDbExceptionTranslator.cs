using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Common.Exceptions;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class SqlServerDbExceptionTranslator : IDbExceptionTranslator
{
    public Exception? Translate(Exception exception) =>
        exception switch
        {
            DbUpdateConcurrencyException => new ConcurrencyConflictException(exception),
            DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } => new UniqueConstraintViolationException(
                exception
            ),
            _ => null,
        };
}
