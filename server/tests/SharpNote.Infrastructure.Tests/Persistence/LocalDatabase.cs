using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SharpNote.Infrastructure.Persistence;
using Xunit.Sdk;

namespace SharpNote.Infrastructure.Tests.Persistence;

/// <summary>
/// A throwaway SQL Server LocalDB database that every test of a class shares. Migrations are applied
/// once when the class starts, which is also the proof that the migrations can be applied at all.
/// </summary>
public sealed class LocalDatabase : IAsyncLifetime
{
    private readonly string _connectionString =
        $"Server=(localdb)\\MSSQLLocalDB;Database=SharpNoteTests_{Guid.CreateVersion7():N};Trusted_Connection=True;TrustServerCertificate=True";

    public bool IsAvailable { get; private set; }

    public Exception? Failure { get; private set; }

    public SharpNoteDbContext CreateContext()
        => new(new DbContextOptionsBuilder<SharpNoteDbContext>().UseSqlServer(_connectionString).Options, TestAccessCodeProtector.Create());

    public async Task InitializeAsync()
    {
        try
        {
            await using var context = CreateContext();
            await context.Database.MigrateAsync();
            IsAvailable = true;
        }
        catch (Exception exception) when (exception is SqlException or InvalidOperationException)
        {
            Failure = exception;
        }
    }

    public async Task DisposeAsync()
    {
        if (!IsAvailable)
        {
            return;
        }

        try
        {
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }
        catch (SqlException)
        {
        }
    }

    public void SkipIfUnavailable()
    {
        if (!IsAvailable)
        {
            throw SkipException.ForSkip($"SQL Server LocalDB is not available: {Failure?.Message}");
        }
    }
}
