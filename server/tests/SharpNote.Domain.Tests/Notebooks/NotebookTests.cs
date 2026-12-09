using SharpNote.Domain.Notebooks;

namespace SharpNote.Domain.Tests.Notebooks;

public class NotebookTests
{
    private static readonly Guid OwnerId = Guid.CreateVersion7();

    private static readonly DateTimeOffset CreatedAtUtc = DateTimeOffset.UnixEpoch;

    [Fact]
    public void Create_sets_the_expected_values()
    {
        var notebook = Notebook.Create(OwnerId, "  My Notes  ", "  About notes  ", "my-notes", CreatedAtUtc);

        Assert.Equal(OwnerId, notebook.OwnerId);
        Assert.Equal("My Notes", notebook.Title);
        Assert.Equal("About notes", notebook.Description);
        Assert.Equal("my-notes", notebook.Slug);
        Assert.Equal(NotebookVisibility.Private, notebook.Visibility);
        Assert.Equal(CreatedAtUtc, notebook.CreatedAtUtc);
        Assert.Equal(CreatedAtUtc, notebook.UpdatedAtUtc);
        Assert.False(notebook.IsTrashed);
    }

    [Fact]
    public void Create_accepts_an_explicit_visibility()
    {
        var notebook = Notebook.Create(OwnerId, "Notes", null, "notes", CreatedAtUtc, NotebookVisibility.Public);

        Assert.Equal(NotebookVisibility.Public, notebook.Visibility);
    }

    [Fact]
    public void Create_generates_a_version_7_identifier() =>
        Assert.Equal(7, Notebook.Create(OwnerId, "Notes", null, "notes", CreatedAtUtc).Id.Version);

    [Fact]
    public void Create_drops_a_blank_description()
    {
        Assert.Null(Notebook.Create(OwnerId, "Notes", "   ", "notes", CreatedAtUtc).Description);
        Assert.Null(Notebook.Create(OwnerId, "Notes", null, "notes", CreatedAtUtc).Description);
    }

    [Fact]
    public void Create_requires_an_owner() =>
        Assert.Throws<ArgumentException>(() => Notebook.Create(Guid.Empty, "Notes", null, "notes", CreatedAtUtc));

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Create_rejects_a_blank_title(string title) =>
        Assert.Throws<ArgumentException>(() => Notebook.Create(OwnerId, title, null, "notes", CreatedAtUtc));

    [Fact]
    public void Create_rejects_a_title_longer_than_the_maximum_length() =>
        Assert.Throws<ArgumentException>(() =>
            Notebook.Create(OwnerId, new string('a', Notebook.MaxTitleLength + 1), null, "notes", CreatedAtUtc)
        );

    [Fact]
    public void Create_rejects_a_description_longer_than_the_maximum_length() =>
        Assert.Throws<ArgumentException>(() =>
            Notebook.Create(OwnerId, "Notes", new string('a', Notebook.MaxDescriptionLength + 1), "notes", CreatedAtUtc)
        );

    [Theory]
    [InlineData("Notes")]
    [InlineData("notes two")]
    [InlineData("")]
    public void Create_rejects_an_invalid_slug(string slug) =>
        Assert.Throws<ArgumentException>(() => Notebook.Create(OwnerId, "Notes", null, slug, CreatedAtUtc));

    [Fact]
    public void Update_metadata_replaces_title_and_description()
    {
        var notebook = CreateNotebook();
        var updatedAtUtc = CreatedAtUtc.AddHours(1);

        notebook.UpdateMetadata("  Renamed  ", "  New description  ", updatedAtUtc);

        Assert.Equal("Renamed", notebook.Title);
        Assert.Equal("New description", notebook.Description);
        Assert.Equal(updatedAtUtc, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Update_metadata_with_the_same_normalized_values_is_a_no_op()
    {
        var notebook = CreateNotebook("notes", "About notes");

        notebook.UpdateMetadata("  Notes  ", "  About notes  ", CreatedAtUtc.AddHours(1));

        Assert.Equal("Notes", notebook.Title);
        Assert.Equal("About notes", notebook.Description);
        Assert.Equal(CreatedAtUtc, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Update_metadata_with_a_blank_description_matching_a_dropped_description_is_a_no_op()
    {
        var notebook = CreateNotebook();

        notebook.UpdateMetadata("Notes", "   ", CreatedAtUtc.AddHours(1));

        Assert.Null(notebook.Description);
        Assert.Equal(CreatedAtUtc, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Update_metadata_clears_the_description_when_it_is_blank()
    {
        var notebook = CreateNotebook("notes", "About notes");

        notebook.UpdateMetadata("Notes", null, CreatedAtUtc.AddHours(1));

        Assert.Null(notebook.Description);
    }

    [Fact]
    public void Editing_the_title_leaves_the_slug_alone()
    {
        var notebook = CreateNotebook("my-notes");

        notebook.UpdateMetadata("A Completely Different Title", null, CreatedAtUtc.AddHours(1));

        Assert.Equal("my-notes", notebook.Slug);
    }

    [Fact]
    public void Change_slug_replaces_the_slug()
    {
        var notebook = CreateNotebook();
        var updatedAtUtc = CreatedAtUtc.AddHours(1);

        notebook.ChangeSlug("renamed", updatedAtUtc);

        Assert.Equal("renamed", notebook.Slug);
        Assert.Equal(updatedAtUtc, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Change_slug_to_the_current_slug_is_a_no_op()
    {
        var notebook = CreateNotebook("my-notes");

        notebook.ChangeSlug("my-notes", CreatedAtUtc.AddHours(1));

        Assert.Equal(CreatedAtUtc, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Change_slug_rejects_an_invalid_slug() =>
        Assert.Throws<ArgumentException>(() => CreateNotebook().ChangeSlug("Not Valid", CreatedAtUtc));

    [Fact]
    public void Change_visibility_makes_the_notebook_publicly_readable()
    {
        var notebook = CreateNotebook();
        var updatedAtUtc = CreatedAtUtc.AddHours(1);

        notebook.ChangeVisibility(NotebookVisibility.Public, updatedAtUtc);

        Assert.Equal(NotebookVisibility.Public, notebook.Visibility);
        Assert.True(notebook.IsPubliclyReadable);
        Assert.Equal(updatedAtUtc, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Change_visibility_to_the_current_visibility_is_a_no_op()
    {
        var notebook = CreateNotebook();

        notebook.ChangeVisibility(NotebookVisibility.Private, CreatedAtUtc.AddHours(1));

        Assert.Equal(CreatedAtUtc, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Change_visibility_rejects_an_unknown_value() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => CreateNotebook().ChangeVisibility((NotebookVisibility)7, CreatedAtUtc));

    [Fact]
    public void Move_to_trash_keeps_the_slug_but_makes_the_notebook_private()
    {
        var notebook = CreateNotebook("my-notes");
        notebook.ChangeVisibility(NotebookVisibility.Public, CreatedAtUtc.AddHours(1));

        notebook.MoveToTrash(CreatedAtUtc.AddHours(2));

        Assert.True(notebook.IsTrashed);
        Assert.Equal(CreatedAtUtc.AddHours(2), notebook.TrashedAtUtc);
        Assert.Equal("my-notes", notebook.Slug);
        Assert.Equal(NotebookVisibility.Private, notebook.Visibility);
        Assert.False(notebook.IsPubliclyReadable);
    }

    [Fact]
    public void Move_to_trash_twice_keeps_the_first_timestamp()
    {
        var notebook = CreateNotebook();
        notebook.MoveToTrash(CreatedAtUtc.AddHours(1));

        notebook.MoveToTrash(CreatedAtUtc.AddHours(2));

        Assert.Equal(CreatedAtUtc.AddHours(1), notebook.TrashedAtUtc);
    }

    [Fact]
    public void Restore_keeps_the_slug_without_making_the_notebook_public_again()
    {
        var notebook = CreateNotebook("my-notes");
        notebook.ChangeVisibility(NotebookVisibility.Public, CreatedAtUtc.AddHours(1));
        notebook.MoveToTrash(CreatedAtUtc.AddHours(2));

        notebook.Restore(CreatedAtUtc.AddHours(3));

        Assert.False(notebook.IsTrashed);
        Assert.Equal("my-notes", notebook.Slug);
        Assert.Equal(NotebookVisibility.Private, notebook.Visibility);
        Assert.False(notebook.IsPubliclyReadable);
        Assert.Equal(CreatedAtUtc.AddHours(3), notebook.UpdatedAtUtc);
    }

    [Fact]
    public void Restore_of_an_active_notebook_is_a_no_op()
    {
        var notebook = CreateNotebook();

        notebook.Restore(CreatedAtUtc.AddHours(1));

        Assert.False(notebook.IsTrashed);
        Assert.Equal(CreatedAtUtc, notebook.UpdatedAtUtc);
    }

    [Fact]
    public void A_trashed_notebook_rejects_metadata_changes() =>
        Assert.Throws<InvalidOperationException>(() => Trashed().UpdateMetadata("Other", null, DateTimeOffset.UnixEpoch));

    [Fact]
    public void A_trashed_notebook_rejects_a_slug_change() =>
        Assert.Throws<InvalidOperationException>(() => Trashed().ChangeSlug("other", DateTimeOffset.UnixEpoch));

    [Fact]
    public void A_trashed_notebook_rejects_a_visibility_change() =>
        Assert.Throws<InvalidOperationException>(() => Trashed().ChangeVisibility(NotebookVisibility.Public, DateTimeOffset.UnixEpoch));

    private static Notebook Trashed()
    {
        var notebook = CreateNotebook();
        notebook.MoveToTrash(CreatedAtUtc.AddHours(1));

        return notebook;
    }

    private static Notebook CreateNotebook(string slug = "notes", string? description = null) =>
        Notebook.Create(OwnerId, "Notes", description, slug, CreatedAtUtc);
}
