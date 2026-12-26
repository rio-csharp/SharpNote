using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SharpNote.Application.Common.Abstractions;
using SharpNote.Application.Media.Abstractions;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Media;

internal sealed class PendingMediaDeletionWorker(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<PendingMediaDeletionWorker> logger
) : BackgroundService
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(60);
    private const int BatchSize = 20;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var processed = await ProcessBatchAsync(stoppingToken);
                if (processed == BatchSize)
                {
                    continue;
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Pending media deletion sweep failed.");
            }

            try
            {
                await Task.Delay(PollInterval, timeProvider, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    internal async Task<int> ProcessBatchAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<SharpNoteDbContext>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        var mediaStorage = scope.ServiceProvider.GetRequiredService<IMediaStorage>();
        var now = timeProvider.GetUtcNow();

        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        var items = await dbContext
            .PendingMediaDeletions.FromSqlInterpolated(
                $"""
                SELECT * FROM "PendingMediaDeletions"
                WHERE "NextAttemptAtUtc" <= {now}
                ORDER BY "NextAttemptAtUtc"
                LIMIT {BatchSize}
                FOR UPDATE SKIP LOCKED
                """
            )
            .ToListAsync(cancellationToken);

        if (items.Count == 0)
        {
            return 0;
        }

        foreach (var item in items)
        {
            try
            {
                await mediaStorage.DeleteAsync(item.StorageKey, cancellationToken);
                dbContext.PendingMediaDeletions.Remove(item);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(
                    ex,
                    "Failed to delete storage object {StorageKey} (attempt {Attempt}).",
                    item.StorageKey,
                    item.Attempts + 1
                );
                item.RecordFailure(timeProvider.GetUtcNow());
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return items.Count;
    }
}
