using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;

namespace SharpNote.Infrastructure.Persistence;

public sealed class SharpNoteDbContext(DbContextOptions<SharpNoteDbContext> options, AccessCodeProtector accessCodeProtector) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<Notebook> Notebooks => Set<Notebook>();

    public DbSet<NotebookShare> NotebookShares => Set<NotebookShare>();

    public DbSet<NotebookAccessCode> NotebookAccessCodes => Set<NotebookAccessCode>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SharpNoteDbContext).Assembly);

        modelBuilder.Entity<NotebookAccessCode>()
            .Property(accessCode => accessCode.Code)
            .HasConversion(accessCodeProtector.Converter);
    }

    // Every commit path can hit a unique index or a stale row, so the translation happens once, here.
    // All four entry points are covered: a path that committed through an uncovered one would surface
    // an EF exception to the caller as a 500 instead of the conflict the feature expects.
    public override int SaveChanges() => Translate(() => base.SaveChanges());

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
        => Translate(() => base.SaveChanges(acceptAllChangesOnSuccess));

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
        => TranslateAsync(() => base.SaveChangesAsync(cancellationToken));

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        => TranslateAsync(() => base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken));

    private static T Translate<T>(Func<T> save)
    {
        try
        {
            return save();
        }
        catch (Exception exception) when (AsDomainException(exception) is { } translated)
        {
            throw translated;
        }
    }

    private static async Task<T> TranslateAsync<T>(Func<Task<T>> save)
    {
        try
        {
            return await save();
        }
        catch (Exception exception) when (AsDomainException(exception) is { } translated)
        {
            throw translated;
        }
    }

    private static Exception? AsDomainException(Exception exception) => exception switch
    {
        DbUpdateConcurrencyException => new ConcurrencyConflictException(exception),
        DbUpdateException { InnerException: SqlException { Number: 2601 or 2627 } } => new UniqueConstraintViolationException(exception),
        _ => null,
    };
}
