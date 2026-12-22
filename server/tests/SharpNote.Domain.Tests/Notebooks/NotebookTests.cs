using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookTests
{
    private static readonly Guid OwnerId = Guid.CreateVersion7();
    private static readonly DateTimeOffset CreatedAt = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Creating_a_notebook_always_starts_private_and_unpinned()
    {
        var notebook = Notebook.Create(OwnerId, "  English Notes  ", "  My description  ", " 📘 ", "english-notes", CreatedAt);

        Assert.Equal(OwnerId, notebook.OwnerId);
        Assert.Equal("English Notes", notebook.Title);
        Assert.Equal("My description", notebook.Description);
        Assert.Equal("📘", notebook.Icon);
        Assert.Equal("english-notes", notebook.Slug);
        Assert.Equal(NotebookVisibility.Private, notebook.Visibility);
        Assert.False(notebook.IsPinned);
        Assert.False(notebook.IsPubliclyReadable);
        Assert.True(notebook.SupportsAccessCode);
        Assert.False(notebook.IsTrashed);
        Assert.Equal(CreatedAt, notebook.CreatedAtUtc);
        Assert.Equal(CreatedAt, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Blank_description_and_icon_normalize_to_null()
    {
        var notebook = Notebook.Create(OwnerId, "Notes", "   ", "   ", "notes", CreatedAt);

        Assert.Null(notebook.Description);
        Assert.Null(notebook.Icon);
    }

    [Theory]
    [InlineData("😀")]
    [InlineData("👍🏽")]
    [InlineData("👩‍💻")]
    [InlineData("🇺🇸")]
    [InlineData("1️⃣")]
    [InlineData("❤️")]
    public void Multi_code_point_single_emoji_icons_are_accepted(string icon)
    {
        var notebook = Notebook.Create(OwnerId, "Notes", null, icon, "notes", CreatedAt);

        Assert.Equal(icon, notebook.Icon);
    }

    [Theory]
    [InlineData("a")]
    [InlineData("中")]
    [InlineData("😀🎉")]
    [InlineData("12")]
    [InlineData("!")]
    public void Invalid_icons_are_rejected(string icon) =>
        Assert.Throws<ArgumentException>(() => Notebook.Create(OwnerId, "Notes", null, icon, "notes", CreatedAt));

    [Fact]
    public void Updating_metadata_advances_timestamp_only_on_real_change_and_keeps_slug()
    {
        var notebook = Notebook.Create(OwnerId, "Notes", "Desc", "📘", "notes", CreatedAt);

        notebook.UpdateMetadata("  Notes  ", "Desc", "📘", CreatedAt.AddHours(1));
        Assert.Equal(CreatedAt, notebook.UpdatedAtUtc);

        notebook.UpdateMetadata("Renamed", "Desc", "📘", CreatedAt.AddHours(2));
        Assert.Equal("Renamed", notebook.Title);
        Assert.Equal("notes", notebook.Slug);
        Assert.Equal(CreatedAt.AddHours(2), notebook.UpdatedAtUtc);

        notebook.UpdateMetadata("Renamed", "Desc", "🚀", CreatedAt.AddHours(1));
        Assert.Equal("🚀", notebook.Icon);
        Assert.Equal(CreatedAt.AddHours(2), notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Pinning_does_not_change_updated_at()
    {
        var notebook = Notebook.Create(OwnerId, "Notes", null, null, "notes", CreatedAt);

        notebook.SetPinned(true);
        Assert.True(notebook.IsPinned);
        Assert.Equal(CreatedAt, notebook.UpdatedAtUtc);

        notebook.SetPinned(false);
        Assert.False(notebook.IsPinned);
        Assert.Equal(CreatedAt, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Trashing_and_restoring_preserve_updated_at_and_clear_publication_and_pin()
    {
        var notebook = Notebook.Create(OwnerId, "Notes", null, null, "notes", CreatedAt);
        var publishedAt = CreatedAt.AddHours(1);
        notebook.ChangeVisibility(NotebookVisibility.Public, publishedAt);
        notebook.SetPinned(true);

        var trashedAt = CreatedAt.AddDays(1);
        notebook.MoveToTrash(trashedAt);

        Assert.True(notebook.IsTrashed);
        Assert.Equal(trashedAt, notebook.TrashedAtUtc);
        Assert.Equal(NotebookVisibility.Private, notebook.Visibility);
        Assert.False(notebook.IsPinned);
        Assert.False(notebook.SupportsAccessCode);
        Assert.Equal(publishedAt, notebook.UpdatedAtUtc);

        notebook.Restore();

        Assert.False(notebook.IsTrashed);
        Assert.Null(notebook.TrashedAtUtc);
        Assert.Equal(NotebookVisibility.Private, notebook.Visibility);
        Assert.False(notebook.IsPinned);
        Assert.True(notebook.SupportsAccessCode);
        Assert.Equal(publishedAt, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Trashed_notebooks_reject_modifications_and_pinning()
    {
        var notebook = Notebook.Create(OwnerId, "Notes", null, null, "notes", CreatedAt);
        notebook.MoveToTrash(CreatedAt.AddMinutes(5));

        Assert.Throws<InvalidOperationException>(() => notebook.UpdateMetadata("Other", null, null, CreatedAt.AddMinutes(6)));
        Assert.Throws<InvalidOperationException>(() => notebook.ChangeSlug("other", CreatedAt.AddMinutes(6)));
        Assert.Throws<InvalidOperationException>(() => notebook.ChangeVisibility(NotebookVisibility.Public, CreatedAt.AddMinutes(6)));
        Assert.Throws<InvalidOperationException>(() => notebook.SetPinned(true));
    }

    [Fact]
    public void Blank_or_oversized_title_is_rejected()
    {
        Assert.ThrowsAny<ArgumentException>(() => Notebook.Create(OwnerId, "  ", null, null, "notes", CreatedAt));
        Assert.Throws<ArgumentException>(() =>
            Notebook.Create(OwnerId, new string('a', Notebook.MaxTitleLength + 1), null, null, "notes", CreatedAt)
        );
    }

    [Fact]
    public void Slug_generation_handles_latin_and_non_latin_titles()
    {
        Assert.Equal("english-learning-2026", NotebookSlug.GenerateFromTitle("English Learning 2026!"));
        var nonLatin = NotebookSlug.GenerateFromTitle("英语学习");
        Assert.True(NotebookSlug.IsValid(nonLatin));
        Assert.StartsWith("nb-", nonLatin, StringComparison.Ordinal);

        var suffixed = NotebookSlug.AppendRandomSuffix(new string('a', NotebookSlug.MaxLength));
        Assert.True(NotebookSlug.IsValid(suffixed));
        Assert.True(suffixed.Length <= NotebookSlug.MaxLength);
    }
}
