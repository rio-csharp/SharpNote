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
    public void Visibility_is_stored_by_name_with_private_default()
    {
        var property = NotebookEntity().FindProperty(nameof(Notebook.Visibility))!;

        Assert.Equal(typeof(string), property.GetTypeMapping().Converter?.ProviderClrType);
        Assert.Equal("character varying(16)", property.GetColumnType());
        Assert.Equal(NotebookVisibility.Private, property.GetDefaultValue());
    }

    [Fact]
    public void Icon_and_pin_are_mapped_on_notebooks()
    {
        var icon = NotebookEntity().FindProperty(nameof(Notebook.Icon))!;
        var pinned = NotebookEntity().FindProperty(nameof(Notebook.IsPinned))!;

        Assert.True(icon.IsNullable);
        Assert.Equal("text", icon.GetColumnType());
        Assert.False(pinned.IsNullable);
        Assert.Equal(false, pinned.GetDefaultValue());
    }

    [Fact]
    public void Notebook_indexes_match_the_target_design()
    {
        var publicIndex = NotebookEntity().GetIndexes().Single(index => index.GetDatabaseName() == "IX_Notebooks_Public_UpdatedAtUtc_Id");
        Assert.Equal("\"Visibility\" = 'Public' AND \"TrashedAtUtc\" IS NULL", publicIndex.GetFilter());
        Assert.DoesNotContain(NotebookEntity().GetIndexes(), index => index.GetDatabaseName() == "IX_Notebooks_Title_Trgm");
        Assert.DoesNotContain(NotebookEntity().GetIndexes(), index => index.GetDatabaseName() == "IX_Notebooks_Description_Trgm");

        var shareEntity = EntityOf<NotebookShare>();
        Assert.Equal(["NotebookId", "RecipientId"], shareEntity.FindPrimaryKey()!.Properties.Select(property => property.Name).ToArray());
        var shareIndex = shareEntity.GetIndexes().Single();
        Assert.Equal("IX_NotebookShares_RecipientId_GrantedAtUtc_NotebookId", shareIndex.GetDatabaseName());

        var codeEntity = EntityOf<NotebookAccessCode>();
        Assert.Equal(["NotebookId"], codeEntity.FindPrimaryKey()!.Properties.Select(property => property.Name).ToArray());
        Assert.Empty(codeEntity.GetIndexes());

        var pageIndex = EntityOf<Page>().GetIndexes().Single(index => index.GetDatabaseName() == "IX_Pages_NotebookId_Active_UpdatedAtUtc");
        Assert.Equal("\"TrashedAtUtc\" IS NULL", pageIndex.GetFilter());
    }

    [Fact]
    public void Access_code_uses_text_column_without_enabled_flag()
    {
        var entity = EntityOf<NotebookAccessCode>();
        var property = entity.FindProperty(nameof(NotebookAccessCode.ProtectedCode))!;

        Assert.Equal("ProtectedCode", property.GetColumnName());
        Assert.Equal("text", property.GetColumnType());
        Assert.Null(entity.FindProperty("Enabled"));
        Assert.Null(entity.FindProperty("Id"));
    }

    [Fact]
    public void Page_and_block_sort_keys_use_ordinal_collation()
    {
        Assert.Equal("C", EntityOf<Page>().FindProperty(nameof(Page.SortKey))!.GetCollation());
        Assert.Equal("C", EntityOf<Block>().FindProperty(nameof(Block.SortKey))!.GetCollation());
    }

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
