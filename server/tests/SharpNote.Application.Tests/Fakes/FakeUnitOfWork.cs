using SharpNote.Application.Common.Abstractions;

namespace SharpNote.Application.Tests.Fakes;

internal sealed class FakeUnitOfWork : IUnitOfWork
{
    public int SaveChangesCount { get; private set; }

    public int DiscardChangesCount { get; private set; }

    public List<FakeTransaction> Transactions { get; } = [];

    public Action? OnSave { get; set; }

    public Exception? SaveFailure { get; set; }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCount++;

        // Captured before the hook runs, so a test can let a racing write land and still fail this save.
        var failure = SaveFailure;
        OnSave?.Invoke();

        return failure is null ? Task.CompletedTask : Task.FromException(failure);
    }

    public void DiscardChanges() => DiscardChangesCount++;

    public Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken)
    {
        var transaction = new FakeTransaction();
        Transactions.Add(transaction);
        return Task.FromResult<ITransaction>(transaction);
    }
}

internal sealed class FakeTransaction : ITransaction
{
    public bool Committed { get; private set; }

    public bool RolledBack { get; private set; }

    public Task CommitAsync(CancellationToken cancellationToken)
    {
        Committed = true;
        return Task.CompletedTask;
    }

    public Task RollbackAsync(CancellationToken cancellationToken)
    {
        RolledBack = true;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
