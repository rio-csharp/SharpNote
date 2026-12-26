using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using SharpNote.Domain.Identity;
using SharpNote.Domain.Media;

namespace SharpNote.Host.Tests;

public class MigrationUpgradeTests
{
    private const string Baseline = "20261222160251_RefactorBlocksAndStorage";

    [Fact]
    public async Task Upgrade_preserves_existing_data_and_initializes_the_deletion_queue_once()
    {
        await using var database = new NotebookSharingDatabase();
        await database.InitializeAsync(applyMigrations: false);
        database.SkipIfUnavailable();
        await using var context = database.CreateContext();
        await context.GetService<IMigrator>().MigrateAsync(Baseline);
        Assert.Equal(Baseline, (await context.Database.GetAppliedMigrationsAsync()).Last());

        var owner = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        var recipientNotebook = Guid.NewGuid();
        var expiredToken = Guid.NewGuid();
        var notebook = Guid.NewGuid();
        var page = Guid.NewGuid();
        var media = Guid.NewGuid();
        var session = Guid.NewGuid();
        await context.Database.ExecuteSqlInterpolatedAsync(
            $"""
            INSERT INTO "Users" ("Id", "UserName", "Email", "DisplayName", "PasswordHash", "CreatedAtUtc")
            VALUES ({owner}, 'owner', 'owner@example.invalid', 'Owner', 'fixture', now()),
                   ({recipient}, 'reader', 'reader@example.invalid', 'Reader', 'fixture', now());
            INSERT INTO "PersonalAccessTokens" ("Id", "UserId", "Name", "TokenPrefix", "TokenHash", "Scope", "CreatedAtUtc", "ExpiresAtUtc")
            VALUES ({expiredToken}, {owner}, 'Expired', 'fixture', repeat('b', 64), 'Read', now() - interval '2 days', now() - interval '1 day');
            INSERT INTO "UserSessions" ("Id", "UserId", "Type", "CreatedAtUtc", "ExpiresAtUtc", "RevokedAtUtc", "RevokedReason")
            VALUES ({session}, {owner}, 'FirstParty', now(), now() + interval '1 day', now(), 'Logout');
            INSERT INTO "Notebooks" ("Id", "OwnerId", "Title", "Slug", "CreatedAtUtc", "UpdatedAtUtc")
            VALUES ({notebook}, {owner}, 'Notes', 'notes', now(), now()),
                   ({recipientNotebook}, {recipient}, 'NOTES', 'other-notes', now(), now());
            INSERT INTO "NotebookShares" ("NotebookId", "RecipientId", "GrantedAtUtc") VALUES ({notebook}, {recipient}, now());
            INSERT INTO "Pages" ("Id", "NotebookId", "Title", "Slug", "SortKey", "CreatedAtUtc", "UpdatedAtUtc")
            VALUES ({page}, {notebook}, 'Page', 'page', 'a', now(), now());
            INSERT INTO "Blocks" ("Id", "PageId", "Type", "ContentJson", "PlainText", "SortKey", "Version")
            SELECT gen_random_uuid(), {page}, 'paragraph', json_build_object('spans', json_build_array(json_build_object('text', '段落 ' || i)))::text,
                   '段落 ' || i, lpad(i::text, 6, '0'), 7 FROM generate_series(1, 5000) i;
            INSERT INTO "MediaAssets" ("Id", "OwnerUserId", "NotebookId", "Kind", "StorageKey", "FileName", "ContentType", "SizeBytes", "Sha256", "CreatedAtUtc")
            VALUES ({media}, {owner}, {notebook}, 'Image', 'keep/image', 'image.png', 'image/png', 1024, repeat('a', 64), now());
            """
        );

        var original = await context
            .Database.SqlQueryRaw<string>("""SELECT "Id"::text || ':' || "ContentJson" AS "Value" FROM "Blocks" ORDER BY "SortKey";""")
            .ToListAsync();
        Assert.Equal(5000, original.Count);
        await context.Database.MigrateAsync();
        Assert.False(await context.PendingMediaDeletions.AnyAsync());
        var pending = PendingMediaDeletion.Create("removed/image", DateTimeOffset.UtcNow);
        context.PendingMediaDeletions.Add(pending);
        await context.SaveChangesAsync();
        await context.Database.MigrateAsync();

        await using var upgraded = database.CreateContext();
        Assert.Empty(await upgraded.Database.GetPendingMigrationsAsync());
        Assert.Equal("owner", (await upgraded.Users.SingleAsync(u => u.Id == owner)).UserName);
        Assert.Equal(owner, (await upgraded.Notebooks.SingleAsync(n => n.Id == notebook && n.Title == "Notes")).OwnerId);
        Assert.Equal(recipient, (await upgraded.Notebooks.SingleAsync(n => n.Id == recipientNotebook && n.Title == "NOTES")).OwnerId);
        Assert.Equal(recipient, (await upgraded.NotebookShares.SingleAsync(s => s.NotebookId == notebook)).RecipientId);
        var token = await upgraded.PersonalAccessTokens.SingleAsync(t => t.Id == expiredToken);
        Assert.Equal(owner, token.UserId);
        Assert.False(token.IsActive(DateTimeOffset.UtcNow));
        Assert.Equal(notebook, (await upgraded.Pages.SingleAsync(p => p.Id == page)).NotebookId);
        var revoked = await upgraded.UserSessions.SingleAsync(s => s.Id == session);
        Assert.Equal(SessionRevocationReason.Logout, revoked.RevokedReason);
        Assert.False(revoked.IsActive(DateTimeOffset.UtcNow));
        var asset = await upgraded.MediaAssets.SingleAsync(a => a.Id == media);
        Assert.Equal(notebook, asset.NotebookId);
        Assert.Equal(owner, asset.OwnerUserId);
        Assert.Equal("keep/image", asset.StorageKey);
        Assert.Equal(1024, asset.SizeBytes);
        Assert.Equal(pending.Id, (await upgraded.PendingMediaDeletions.SingleAsync()).Id);

        var blocks = await upgraded.Blocks.AsNoTracking().OrderBy(b => b.SortKey).ToListAsync();
        Assert.Equal(original, blocks.Select(b => $"{b.Id}:{b.ContentJson}"));
        Assert.All(blocks, (block, index) =>
        {
            Assert.Equal(page, block.PageId);
            Assert.Equal("paragraph", block.Type);
            Assert.Equal($"段落 {index + 1}", block.PlainText);
            Assert.Equal($"{index + 1:D6}", block.SortKey);
            Assert.Equal(7, block.Version);
        });
    }
}
