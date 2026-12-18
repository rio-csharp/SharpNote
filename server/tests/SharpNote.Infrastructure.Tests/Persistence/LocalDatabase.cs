using System.Net.Sockets;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Tests.Persistence;

/// <summary>
/// A throwaway PostgreSQL database that every test of a class shares. Migrations are applied
/// once when the class starts, which is also the proof that the migrations can be applied at all.
/// </summary>
public sealed class LocalDatabase : IAsyncLifetime
{
    private const string DefaultAdminConnectionString =
        "Host=localhost;Port=5432;Username=sharpnote;Password=sharpnote_dev_password;Timeout=3";

    private readonly string _connectionString = BuildConnectionString();

    public bool IsAvailable { get; private set; }

    public Exception? Failure { get; private set; }

    public SharpNoteDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<SharpNoteDbContext>().UseNpgsql(_connectionString).Options);

    public async ValueTask InitializeAsync()
    {
        if (!await CanConnectToServerAsync())
        {
            return;
        }

        await using var context = CreateContext();
        await context.Database.MigrateAsync();
        IsAvailable = true;
    }

    private async Task<bool> CanConnectToServerAsync()
    {
        var probeBuilder = new NpgsqlConnectionStringBuilder(_connectionString) { Database = "postgres" };
        try
        {
            await using var connection = new NpgsqlConnection(probeBuilder.ConnectionString);
            await connection.OpenAsync();
            return true;
        }
        catch (Exception exception) when (exception.GetBaseException() is SocketException or TimeoutException)
        {
            Failure = exception;
            return false;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!IsAvailable)
        {
            return;
        }

        try
        {
            NpgsqlConnection.ClearAllPools();
            await using var context = CreateContext();
            await context.Database.EnsureDeletedAsync();
        }
        catch (NpgsqlException) { }
    }

    public void SkipIfUnavailable()
    {
        if (Failure is not null)
        {
            if (
                string.Equals(
                    Environment.GetEnvironmentVariable("SHARPNOTE_REQUIRE_TEST_POSTGRES"),
                    "true",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                Assert.Fail($"PostgreSQL is required in this environment but unavailable: {Failure.Message}");
            }

            Assert.Skip($"PostgreSQL is not available: {Failure.Message}");
        }
    }

    private static string BuildConnectionString()
    {
        var baseConnectionString = Environment.GetEnvironmentVariable("SHARPNOTE_TEST_POSTGRES");
        var builder = new NpgsqlConnectionStringBuilder(
            string.IsNullOrWhiteSpace(baseConnectionString) ? DefaultAdminConnectionString : baseConnectionString
        )
        {
            Database = $"sharpnote_tests_{Guid.CreateVersion7():N}",
        };
        return builder.ConnectionString;
    }
}
