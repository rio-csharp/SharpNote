using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using SharpNote.Application.Common.Exceptions;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence;

public sealed class SharpNoteDbContext(DbContextOptions<SharpNoteDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(SharpNoteDbContext).Assembly);

    // Every commit path can hit a unique index, so the translation happens once, here.
    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is SqlException { Number: 2601 or 2627 })
        {
            throw new UniqueConstraintViolationException(exception);
        }
    }
}
