using Microsoft.EntityFrameworkCore;
using SharpNote.Domain.Identity;

namespace SharpNote.Infrastructure.Persistence;

public sealed class SharpNoteDbContext(DbContextOptions<SharpNoteDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
        => modelBuilder.ApplyConfigurationsFromAssembly(typeof(SharpNoteDbContext).Assembly);
}
