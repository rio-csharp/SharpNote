using SharpNote.Application.Common.Abstractions;

namespace SharpNote.Infrastructure.Tests.Notebooks;

/// <summary>
/// Runs a competing write from another connection immediately before the first save, so a test can force
/// the race the production code has to survive. Later saves go straight to the inner unit of work.
/// </summary>
internal sealed class RacingUnitOfWork(IUnitOfWork inner, Action race) : IUnitOfWork
{
    private int _raced;

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        if (Interlocked.Exchange(ref _raced, 1) == 0)
        {
            race();
        }

        await inner.SaveChangesAsync(cancellationToken);
    }

    public void DiscardChanges() => inner.DiscardChanges();

    public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken)
        => inner.BeginTransactionAsync(cancellationToken);
}
