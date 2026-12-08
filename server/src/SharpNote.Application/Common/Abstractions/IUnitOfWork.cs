namespace SharpNote.Application.Common.Abstractions;

public interface IUnitOfWork
{
    Task SaveChangesAsync(CancellationToken cancellationToken);

    void DiscardChanges();

    Task<ITransaction> BeginTransactionAsync(CancellationToken cancellationToken);
}
