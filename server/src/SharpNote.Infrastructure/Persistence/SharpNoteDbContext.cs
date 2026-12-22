using Microsoft.EntityFrameworkCore;
using SharpNote.Domain.Ai;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;
using SharpNote.Domain.Pronunciations;
using SharpNote.Domain.Security;

namespace SharpNote.Infrastructure.Persistence;

public sealed class SharpNoteDbContext(DbContextOptions<SharpNoteDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();

    public DbSet<UserSession> UserSessions => Set<UserSession>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<PersonalAccessToken> PersonalAccessTokens => Set<PersonalAccessToken>();

    public DbSet<OAuthClient> OAuthClients => Set<OAuthClient>();

    public DbSet<OAuthAuthorizationCode> OAuthAuthorizationCodes => Set<OAuthAuthorizationCode>();

    public DbSet<OAuthGrant> OAuthGrants => Set<OAuthGrant>();

    public DbSet<Notebook> Notebooks => Set<Notebook>();

    public DbSet<NotebookShare> NotebookShares => Set<NotebookShare>();

    public DbSet<NotebookAccessCode> NotebookAccessCodes => Set<NotebookAccessCode>();

    public DbSet<Page> Pages => Set<Page>();

    public DbSet<Block> Blocks => Set<Block>();

    public DbSet<AiSession> AiSessions => Set<AiSession>();

    public DbSet<AiMessage> AiMessages => Set<AiMessage>();

    public DbSet<MediaAsset> MediaAssets => Set<MediaAsset>();

    public DbSet<UserStorageConfig> UserStorageConfigs => Set<UserStorageConfig>();

    public DbSet<UserVault> UserVaults => Set<UserVault>();

    public DbSet<WordPronunciation> WordPronunciations => Set<WordPronunciation>();

    public DbSet<PronunciationDailyUsage> PronunciationDailyUsages => Set<PronunciationDailyUsage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasPostgresExtension("pg_trgm");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(SharpNoteDbContext).Assembly);
    }
}
