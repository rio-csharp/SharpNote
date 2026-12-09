using Microsoft.EntityFrameworkCore.Storage;
using SharpNote.Application.Common.Abstractions;

namespace SharpNote.Infrastructure.Persistence;

internal sealed class UnitOfWork(SharpNoteDbContext dbContext, IDbExceptionTranslator exceptionTranslator) : IUnitOfWork
{
    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception exception) when (exceptionTranslator.Translate(exception) is { } translated)
        {
            throw translated;
        }
    }

    public void DiscardChanges() => dbContext.ChangeTracker.Clear();

    public async Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken) =>
        new Transaction(await dbContext.Database.BeginTransactionAsync(cancellationToken));

    private sealed class Transaction(IDbContextTransaction transaction) : ITransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken) => transaction.CommitAsync(cancellationToken);

        public Task RollbackAsync(CancellationToken cancellationToken) => transaction.RollbackAsync(cancellationToken);

        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }
}
