namespace SharpNote.Infrastructure.Persistence;

internal interface IDbExceptionTranslator
{
    Exception? Translate(Exception exception);
}
