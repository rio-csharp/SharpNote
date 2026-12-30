using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace SharpNote.Infrastructure.Persistence;

internal static class AdvisoryLockExtensions
{
    public static Task AcquireAdvisoryXactLockAsync(this SharpNoteDbContext dbContext, string lockName, CancellationToken cancellationToken)
    {
        var lockKey = ComputeLockKey(lockName);
        return dbContext.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({lockKey})", cancellationToken);
    }

    private static long ComputeLockKey(string value)
    {
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(Encoding.UTF8.GetBytes(value), hash);
        return BitConverter.ToInt64(hash);
    }
}
