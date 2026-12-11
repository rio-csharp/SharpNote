using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Tests.Pages;

public class PageTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_sets_kind_and_content_capability()
    {
        var notebookId = Guid.CreateVersion7();

        var doc = Page.Create(notebookId, null, PageKind.Document, "  Doc  ", "doc", SortKeys.First(), CreatedAt);
        var folder = Page.Create(notebookId, doc.Id, PageKind.Folder, "Folder", "folder", SortKeys.First(), CreatedAt);

        Assert.True(doc.CanHaveContent);
        Assert.Equal("Doc", doc.Title);
        Assert.False(folder.CanHaveContent);
        Assert.Equal(doc.Id, folder.ParentId);
        Assert.False(doc.IsArchived);
        Assert.False(doc.IsTrashed);
    }

    [Fact]
    public void Update_and_change_slug_modify_active_page_and_reject_trashed_page()
    {
        var page = Page.Create(Guid.CreateVersion7(), null, PageKind.Document, "Title", "title", SortKeys.First(), CreatedAt);
        var updatedAt = CreatedAt.AddMinutes(5);

        page.Update("New Title", true, updatedAt);
        Assert.Equal("New Title", page.Title);
        Assert.True(page.IsArchived);
        Assert.Equal(updatedAt, page.UpdatedAtUtc);

        page.ChangeSlug("new-title", updatedAt.AddMinutes(1));
        Assert.Equal("new-title", page.Slug);

        page.MoveToTrash(page.Id, updatedAt.AddMinutes(2));
        Assert.True(page.IsTrashed);
        Assert.True(page.IsTrashRoot);

        Assert.Throws<InvalidOperationException>(() => page.Update("Again", false, updatedAt.AddMinutes(3)));
        Assert.Throws<InvalidOperationException>(() => page.ChangeSlug("again", updatedAt.AddMinutes(3)));
        Assert.Throws<InvalidOperationException>(() => page.MoveTo(null, "a", updatedAt.AddMinutes(3)));
    }

    [Fact]
    public void MoveTo_rejects_self_parent()
    {
        var page = Page.Create(Guid.CreateVersion7(), null, PageKind.Folder, "Folder", "folder", SortKeys.First(), CreatedAt);

        Assert.Throws<InvalidOperationException>(() => page.MoveTo(page.Id, "b", CreatedAt.AddMinutes(1)));
    }

    [Fact]
    public void RestoreToRoot_clears_parent_and_trash_state()
    {
        var parentId = Guid.CreateVersion7();
        var page = Page.Create(Guid.CreateVersion7(), parentId, PageKind.Document, "Child", "child", "a", CreatedAt);
        page.MoveToTrash(page.Id, CreatedAt.AddMinutes(1));

        page.RestoreToRoot("z", CreatedAt.AddMinutes(2));

        Assert.Null(page.ParentId);
        Assert.Equal("z", page.SortKey);
        Assert.False(page.IsTrashed);
        Assert.Null(page.TrashedRootId);
    }

    [Theory]
    [InlineData("Hello, World!", "hello-world")]
    [InlineData("   ", "page")]
    [InlineData("中文标题", "page")]
    [InlineData("C# 14 & .NET 10", "c-14-net-10")]
    public void PageSlug_FromTitle_generates_valid_slug(string title, string expected)
    {
        var slug = PageSlug.FromTitle(title);

        Assert.Equal(expected, slug);
        Assert.True(PageSlug.IsValid(slug));
    }

    [Fact]
    public void PageSortKeys_rebalances_when_key_exceeds_threshold()
    {
        var notebookId = Guid.CreateVersion7();
        var siblings = new List<Page>();
        var first = Page.Create(notebookId, null, PageKind.Document, "First", "first", SortKeys.First(), CreatedAt);
        siblings.Add(first);

        for (var i = 0; i < 60; i++)
        {
            var key = SortKeys.KeyForInsert(siblings, 0);
            var next = Page.Create(notebookId, null, PageKind.Document, $"P{i}", $"p-{i}", key, CreatedAt);
            siblings.Insert(0, next);
        }

        Assert.All(siblings, page => Assert.True(page.SortKey.Length <= SortKeys.RebalanceThreshold));
        for (var i = 1; i < siblings.Count; i++)
        {
            Assert.True(string.CompareOrdinal(siblings[i - 1].SortKey, siblings[i].SortKey) < 0);
        }
    }

    [Theory]
    [InlineData("i", "i")]
    [InlineData("1", "10")]
    public void PageSortKeys_rebalances_when_siblings_have_no_ordered_gap(string lower, string upper)
    {
        var notebookId = Guid.CreateVersion7();
        var a = Page.Create(notebookId, null, PageKind.Document, "A", "a", lower, CreatedAt);
        var b = Page.Create(notebookId, null, PageKind.Document, "B", "b", upper, CreatedAt);
        var siblings = new[] { a, b };

        var middle = SortKeys.KeyForInsert(siblings, 1);

        Assert.True(string.CompareOrdinal(a.SortKey, middle) < 0);
        Assert.True(string.CompareOrdinal(middle, b.SortKey) < 0);
    }

    [Fact]
    public void PageSlug_SuffixSearchPrefix_matches_short_and_truncated_suffixed_slugs()
    {
        Assert.Equal("guides-", PageSlug.SuffixSearchPrefix("guides"));
        Assert.StartsWith(PageSlug.SuffixSearchPrefix("guides"), PageSlug.WithSuffix("guides", 2), StringComparison.Ordinal);

        var maxSlug = new string('a', PageSlug.MaxLength);
        var prefix = PageSlug.SuffixSearchPrefix(maxSlug);
        Assert.StartsWith(prefix, PageSlug.WithSuffix(maxSlug, 2), StringComparison.Ordinal);
        Assert.StartsWith(prefix, PageSlug.WithSuffix(maxSlug, 10_000), StringComparison.Ordinal);
    }
}
