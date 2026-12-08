using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using SharpNote.Domain.Notebooks;
using SharpNote.Infrastructure.Notebooks;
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
        var property = NotebookEntity().FindProperty("RowVersion")!;

        Assert.True(property.IsConcurrencyToken);
        Assert.Equal(ValueGenerated.OnAddOrUpdate, property.ValueGenerated);
    }

    [Fact]
    public void Visibility_is_stored_by_name()
    {
        var property = NotebookEntity().FindProperty(nameof(Notebook.Visibility))!;

        Assert.Equal(typeof(string), property.GetTypeMapping().Converter?.ProviderClrType);
        Assert.Equal("nvarchar(16)", property.GetColumnType());
    }

    [Fact]
    public void The_catalog_index_covers_public_ordering()
        => Assert.NotNull(FindIndex("Visibility", "TrashedAtUtc", "UpdatedAtUtc"));

    [Fact]
    public void The_trash_index_covers_the_owner_listing()
        => Assert.NotNull(FindIndex("OwnerId", "TrashedAtUtc"));

    [Fact]
    public void An_access_code_is_stored_encrypted_in_a_fixed_width_column()
    {
        var property = EntityOf<NotebookAccessCode>().FindProperty(nameof(NotebookAccessCode.Code))!;

        Assert.Equal(typeof(string), property.GetTypeMapping().Converter?.ProviderClrType);
        Assert.Equal($"nvarchar({AccessCodeProtector.ProtectedLength})", property.GetColumnType());
    }

    private static IIndex? FindIndex(params string[] columns)
        => NotebookEntity()
            .GetIndexes()
            .SingleOrDefault(index => index.Properties.Select(property => property.Name).SequenceEqual(columns));

    private static IEntityType NotebookEntity() => EntityOf<Notebook>();

    private static IEntityType EntityOf<T>()
    {
        using var context = new SharpNoteDbContext(new DbContextOptionsBuilder<SharpNoteDbContext>()
            .UseSqlServer("Server=localhost;Database=SharpNoteModel;Trusted_Connection=True;TrustServerCertificate=True")
            .Options, TestAccessCodeProtector.Create());

        return context.Model.FindEntityType(typeof(T))!;
    }
}
