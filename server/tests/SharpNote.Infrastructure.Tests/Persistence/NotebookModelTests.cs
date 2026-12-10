using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using SharpNote.Domain.Blocks;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;
using SharpNote.Infrastructure.Persistence;

namespace SharpNote.Infrastructure.Tests.Persistence;

public class NotebookModelTests
{
    [Fact]
    public void Slugs_are_unique_per_owner()
    {
        var index = NotebookEntity()
            .GetIndexes()
            .Single(index => index.Properties.Select(property => property.Name).SequenceEqual(["OwnerId", "Slug"]));

        Assert.True(index.IsUnique);
        Assert.Equal("IX_Notebooks_OwnerId_Slug", index.GetDatabaseName());
    }

    [Fact]
    public void A_row_version_guards_lifecycle_changes()
    {
        var property = NotebookEntity().FindProperty("xmin")!;

        Assert.True(property.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, property.ValueGenerated);
    }

    [Fact]
    public void Visibility_is_stored_by_name()
    {
        var property = NotebookEntity().FindProperty(nameof(Notebook.Visibility))!;

        Assert.Equal(typeof(string), property.GetTypeMapping().Converter?.ProviderClrType);
        Assert.Equal("character varying(16)", property.GetColumnType());
    }

    [Fact]
    public void The_catalog_index_covers_public_ordering() => Assert.NotNull(FindIndex("Visibility", "TrashedAtUtc", "UpdatedAtUtc"));

    [Fact]
    public void The_trash_index_covers_the_owner_listing() => Assert.NotNull(FindIndex("OwnerId", "TrashedAtUtc"));

    [Fact]
    public void An_access_code_is_stored_encrypted_in_a_bounded_column()
    {
        var property = EntityOf<NotebookAccessCode>().FindProperty(nameof(NotebookAccessCode.ProtectedCode))!;

        Assert.Equal("Code", property.GetColumnName());
        Assert.Equal($"character varying({NotebookAccessCode.MaxProtectedCodeLength})", property.GetColumnType());
    }

    [Fact]
    public void Page_and_block_sort_keys_use_ordinal_collation()
    {
        Assert.Equal("C", EntityOf<Page>().FindProperty(nameof(Page.SortKey))!.GetCollation());
        Assert.Equal("C", EntityOf<Block>().FindProperty(nameof(Block.SortKey))!.GetCollation());
    }

    [Fact]
    public void Searchable_text_columns_have_pg_trgm_gin_indexes()
    {
        var blockIndex = EntityOf<Block>().GetIndexes().Single(index => index.GetDatabaseName() == "IX_Blocks_PlainText_Trgm");
        var pageIndex = EntityOf<Page>().GetIndexes().Single(index => index.GetDatabaseName() == "IX_Pages_Title_Trgm");
        var notebookTitleIndex = NotebookEntity().GetIndexes().Single(index => index.GetDatabaseName() == "IX_Notebooks_Title_Trgm");

        Assert.Equal("gin", blockIndex.GetMethod());
        Assert.Equal(["gin_trgm_ops"], blockIndex.GetOperators());
        Assert.Equal("gin", pageIndex.GetMethod());
        Assert.Equal("gin", notebookTitleIndex.GetMethod());
    }

    private static IIndex? FindIndex(params string[] columns) =>
        NotebookEntity().GetIndexes().SingleOrDefault(index => index.Properties.Select(property => property.Name).SequenceEqual(columns));

    private static IEntityType NotebookEntity() => EntityOf<Notebook>();

    private static IEntityType EntityOf<T>()
    {
        using var context = new SharpNoteDbContext(
            new DbContextOptionsBuilder<SharpNoteDbContext>()
                .UseNpgsql("Host=localhost;Database=sharpnote_model;Username=sharpnote;Password=sharpnote")
                .Options
        );

        return context.GetService<IDesignTimeModel>().Model.FindEntityType(typeof(T))!;
    }
}
