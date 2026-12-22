using SharpNote.Domain.Pages;
using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Tests.Pages;

public class PageTests
{
    private static readonly DateTimeOffset CreatedAt = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Create_normalizes_title_and_icon_and_initializes_active_state()
    {
        var notebookId = Guid.CreateVersion7();

        var page = Page.Create(notebookId, null, "  Doc  ", "  📘  ", "doc", SortKeys.First(), CreatedAt);
        var child = Page.Create(notebookId, page.Id, "Child", "   ", "child", SortKeys.First(), CreatedAt);

        Assert.Equal("Doc", page.Title);
        Assert.Equal("📘", page.Icon);
        Assert.Null(child.Icon);
        Assert.Equal(page.Id, child.ParentId);
        Assert.False(page.IsTrashed);
        Assert.Null(page.TrashedAtUtc);
        Assert.Null(page.TrashedRootId);
        Assert.Equal(CreatedAt, page.UpdatedAtUtc);
    }

    [Fact]
    public void Create_and_ChangeIcon_reject_invalid_emoji()
    {
        var notebookId = Guid.CreateVersion7();

        Assert.Throws<ArgumentException>(() => Page.Create(notebookId, null, "Doc", "abc", "doc", SortKeys.First(), CreatedAt));

        var page = Page.Create(notebookId, null, "Doc", "📘", "doc", SortKeys.First(), CreatedAt);
        Assert.Throws<ArgumentException>(() => page.ChangeIcon("📘📗", CreatedAt.AddMinutes(1)));
    }

    [Fact]
    public void ChangeTitle_ChangeIcon_and_ChangeSlug_modify_active_page_and_advance_timestamp_monotonically()
    {
        var page = Page.Create(Guid.CreateVersion7(), null, "Title", null, "title", SortKeys.First(), CreatedAt);
        var t1 = CreatedAt.AddMinutes(5);

        page.ChangeTitle("New Title", t1);
        Assert.Equal("New Title", page.Title);
        Assert.Equal(t1, page.UpdatedAtUtc);

        page.ChangeTitle("New Title", t1.AddMinutes(5));
        Assert.Equal(t1, page.UpdatedAtUtc);

        page.ChangeIcon("🚀", t1.AddMinutes(-2));
        Assert.Equal("🚀", page.Icon);
        Assert.Equal(t1, page.UpdatedAtUtc);

        page.ChangeIcon(null, t1.AddMinutes(1));
        Assert.Null(page.Icon);
        Assert.Equal(t1.AddMinutes(1), page.UpdatedAtUtc);

        page.ChangeSlug("new-title", t1.AddMinutes(2));
        Assert.Equal("new-title", page.Slug);
        Assert.Equal(t1.AddMinutes(2), page.UpdatedAtUtc);

        page.MoveToTrash(page.Id, t1.AddMinutes(3));
        Assert.True(page.IsTrashed);
        Assert.True(page.IsTrashRoot);

        Assert.Throws<InvalidOperationException>(() => page.ChangeTitle("Again", t1.AddMinutes(4)));
        Assert.Throws<InvalidOperationException>(() => page.ChangeIcon("🔥", t1.AddMinutes(4)));
        Assert.Throws<InvalidOperationException>(() => page.ChangeSlug("again", t1.AddMinutes(4)));
        Assert.Throws<InvalidOperationException>(() => page.MoveTo(null, "a"));
        Assert.Throws<InvalidOperationException>(() => page.MarkContentChanged(t1.AddMinutes(4)));
    }

    [Fact]
    public void MoveTo_and_MarkContentChanged_preserve_expected_timestamps()
    {
        var parentId = Guid.CreateVersion7();
        var page = Page.Create(Guid.CreateVersion7(), null, "Doc", null, "doc", "a", CreatedAt);

        page.MoveTo(parentId, "b");
        Assert.Equal(parentId, page.ParentId);
        Assert.Equal("b", page.SortKey);
        Assert.Equal(CreatedAt, page.UpdatedAtUtc);

        var contentAt = CreatedAt.AddHours(1);
        page.MarkContentChanged(contentAt);
        Assert.Equal(contentAt, page.UpdatedAtUtc);

        page.MarkContentChanged(CreatedAt.AddMinutes(10));
        Assert.Equal(contentAt, page.UpdatedAtUtc);
    }

    [Fact]
    public void MoveTo_rejects_self_parent_and_empty_parent()
    {
        var page = Page.Create(Guid.CreateVersion7(), null, "Doc", null, "doc", SortKeys.First(), CreatedAt);

        Assert.Throws<InvalidOperationException>(() => page.MoveTo(page.Id, "b"));
        Assert.Throws<ArgumentException>(() => page.MoveTo(Guid.Empty, "b"));
    }

    [Fact]
    public void MoveToTrash_and_Restore_preserve_UpdatedAtUtc_and_detach_root_parent()
    {
        var parentId = Guid.CreateVersion7();
        var root = Page.Create(Guid.CreateVersion7(), parentId, "Root", null, "root", "a", CreatedAt);
        var child = Page.Create(root.NotebookId, root.Id, "Child", null, "child", "a", CreatedAt);
        var trashAt = CreatedAt.AddMinutes(10);

        root.MoveToTrash(root.Id, trashAt);
        child.MoveToTrash(root.Id, trashAt);

        Assert.Null(root.ParentId);
        Assert.Equal(root.Id, child.ParentId);
        Assert.Equal(CreatedAt, root.UpdatedAtUtc);
        Assert.Equal(CreatedAt, child.UpdatedAtUtc);
        Assert.True(root.IsTrashRoot);
        Assert.False(child.IsTrashRoot);

        root.RestoreRoot("z");
        child.RestoreMember();

        Assert.Null(root.ParentId);
        Assert.Equal("z", root.SortKey);
        Assert.Equal(root.Id, child.ParentId);
        Assert.False(root.IsTrashed);
        Assert.False(child.IsTrashed);
        Assert.Null(root.TrashedRootId);
        Assert.Null(child.TrashedRootId);
        Assert.Equal(CreatedAt, root.UpdatedAtUtc);
        Assert.Equal(CreatedAt, child.UpdatedAtUtc);
    }

    [Theory]
    [InlineData("Hello, World!", "hello-world")]
    [InlineData("Café Résumé", "cafe-resume")]
    [InlineData("C# 14 & .NET 10", "c-14-net-10")]
    public void PageSlug_GenerateFromTitle_transliterates_and_normalizes(string title, string expected)
    {
        var slug = PageSlug.GenerateFromTitle(title);

        Assert.Equal(expected, slug);
        Assert.True(PageSlug.IsValid(slug));
    }

    [Theory]
    [InlineData("   ")]
    [InlineData("中文标题")]
    public void PageSlug_GenerateFromTitle_falls_back_to_random_page_slug(string title)
    {
        var slug = PageSlug.GenerateFromTitle(title);

        Assert.Matches("^page-[a-z0-9]{8}$", slug);
        Assert.True(PageSlug.IsValid(slug));
    }

    [Fact]
    public void PageSlug_AppendRandomSuffix_keeps_valid_length_even_at_max()
    {
        var maxSlug = new string('a', PageSlug.MaxLength);
        var suffixed = PageSlug.AppendRandomSuffix(maxSlug);

        Assert.True(PageSlug.IsValid(suffixed));
        Assert.True(suffixed.Length <= PageSlug.MaxLength);
        Assert.Matches("-[a-z0-9]{6}$", suffixed);
    }

    [Fact]
    public void PageSortKeys_rebalances_when_key_exceeds_threshold()
    {
        var notebookId = Guid.CreateVersion7();
        var siblings = new List<Page>();
        var first = Page.Create(notebookId, null, "First", null, "first", SortKeys.First(), CreatedAt);
        siblings.Add(first);

        for (var i = 0; i < 60; i++)
        {
            var key = SortKeys.KeyForInsert(siblings, 0);
            var next = Page.Create(notebookId, null, $"P{i}", null, $"p-{i}", key, CreatedAt);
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
        var a = Page.Create(notebookId, null, "A", null, "a", lower, CreatedAt);
        var b = Page.Create(notebookId, null, "B", null, "b", upper, CreatedAt);
        var siblings = new[] { a, b };

        var middle = SortKeys.KeyForInsert(siblings, 1);

        Assert.True(string.CompareOrdinal(a.SortKey, middle) < 0);
        Assert.True(string.CompareOrdinal(middle, b.SortKey) < 0);
    }
}
