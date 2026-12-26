using Microsoft.EntityFrameworkCore;
using SharpNote.Infrastructure.Persistence;
using SharpNote.Infrastructure.Tests.Persistence;

namespace SharpNote.Infrastructure.Tests.Pronunciations;

public sealed class PronunciationQuotaConcurrencyTests(LocalDatabase database) : IClassFixture<LocalDatabase>
{
    [Fact]
    public async Task Concurrent_instances_respect_daily_pronunciation_quota_without_overshoot_or_conflict()
    {
        database.SkipIfUnavailable();

        var dateUtc = new DateOnly(2026, 12, 26);
        const int dailyLimit = 5;
        const int concurrentCallers = 20;

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        async Task<bool> TryConsumeAsync()
        {
            await using var context = database.CreateContext();
            var repository = new WordPronunciationRepository(context);
            await startGate.Task;
            return await repository.TryConsumeDailyQuotaAsync(dateUtc, dailyLimit, CancellationToken.None);
        }

        var tasks = Enumerable.Range(0, concurrentCallers).Select(_ => Task.Run(TryConsumeAsync)).ToArray();
        startGate.SetResult();
        var outcomes = await Task.WhenAll(tasks);

        Assert.Equal(dailyLimit, outcomes.Count(allowed => allowed));
        Assert.Equal(concurrentCallers - dailyLimit, outcomes.Count(allowed => !allowed));

        await using var verify = database.CreateContext();
        var persisted = await verify.PronunciationDailyUsages.SingleAsync(usage => usage.DateUtc == dateUtc);
        Assert.Equal(dailyLimit, persisted.RequestCount);
    }
}
