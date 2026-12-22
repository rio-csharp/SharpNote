using SharpNote.Domain.Blocks;
using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Tests.Blocks;

public class BlockTests
{
    [Fact]
    public void Create_initializes_version_and_fields()
    {
        var pageId = Guid.CreateVersion7();

        var block = Block.Create(pageId, null, BlockTypes.Paragraph, "{\"spans\":[]}", "", SortKeys.First());

        Assert.Equal(pageId, block.PageId);
        Assert.Null(block.ParentBlockId);
        Assert.Equal(BlockTypes.Paragraph, block.Type);
        Assert.Equal(1, block.Version);
    }

    [Fact]
    public void Create_rejects_unknown_type_and_empty_ids()
    {
        Assert.Throws<ArgumentException>(() => Block.Create(Guid.Empty, null, BlockTypes.Paragraph, "{}", "", SortKeys.First()));
        Assert.Throws<ArgumentException>(() =>
            Block.Create(Guid.CreateVersion7(), Guid.Empty, BlockTypes.Paragraph, "{}", "", SortKeys.First())
        );
        Assert.Throws<ArgumentException>(() => Block.Create(Guid.CreateVersion7(), null, "unknown-type", "{}", "", SortKeys.First()));
    }

    [Fact]
    public void Update_and_MoveTo_increment_version_only_on_change_and_Rekey_does_not()
    {
        var pageId = Guid.CreateVersion7();
        var parentId = Guid.CreateVersion7();
        var block = Block.Create(pageId, null, BlockTypes.Paragraph, "{}", "old", SortKeys.First());

        Assert.False(block.Update(BlockTypes.Paragraph, "{}", "old"));
        Assert.Equal(1, block.Version);

        Assert.True(block.Update(BlockTypes.Heading, "{\"level\":1,\"spans\":[]}", "new"));
        Assert.Equal(BlockTypes.Heading, block.Type);
        Assert.Equal("new", block.PlainText);
        Assert.Equal(2, block.Version);

        Assert.False(block.MoveTo(null, SortKeys.First()));
        Assert.Equal(2, block.Version);

        Assert.True(block.MoveTo(parentId, "z"));
        Assert.Equal(parentId, block.ParentBlockId);
        Assert.Equal("z", block.SortKey);
        Assert.Equal(3, block.Version);

        block.Rekey("a");
        Assert.Equal("a", block.SortKey);
        Assert.Equal(3, block.Version);
    }

    [Fact]
    public void MoveTo_rejects_self_parent()
    {
        var block = Block.Create(Guid.CreateVersion7(), null, BlockTypes.Quote, "{}", "", SortKeys.First());

        Assert.Throws<InvalidOperationException>(() => block.MoveTo(block.Id, "b"));
    }

    [Fact]
    public void BlockTypes_distinguishes_container_and_leaf_blocks()
    {
        Assert.True(BlockTypes.CanHaveChildren(BlockTypes.Quote));
        Assert.True(BlockTypes.CanHaveChildren(BlockTypes.Callout));
        Assert.True(BlockTypes.CanHaveChildren(BlockTypes.Toggle));
        Assert.True(BlockTypes.CanHaveChildren(BlockTypes.BulletedList));
        Assert.True(BlockTypes.CanHaveChildren(BlockTypes.NumberedList));
        Assert.True(BlockTypes.CanHaveChildren(BlockTypes.Todo));
        Assert.True(BlockTypes.CanHaveChildren(BlockTypes.Footnote));

        Assert.False(BlockTypes.CanHaveChildren(BlockTypes.Paragraph));
        Assert.False(BlockTypes.CanHaveChildren(BlockTypes.Heading));
        Assert.False(BlockTypes.CanHaveChildren(BlockTypes.Code));
        Assert.False(BlockTypes.CanHaveChildren(BlockTypes.Divider));
        Assert.False(BlockTypes.CanHaveChildren(BlockTypes.Table));
        Assert.False(BlockTypes.CanHaveChildren(BlockTypes.Image));
        Assert.False(BlockTypes.CanHaveChildren(BlockTypes.Audio));
        Assert.False(BlockTypes.CanHaveChildren(BlockTypes.Math));

        Assert.Equal(15, BlockTypes.All.Count);
        Assert.Equal(BlockTypes.All.Count, BlockTypes.All.Distinct(StringComparer.Ordinal).Count());
        Assert.All(BlockTypes.All, type => Assert.True(BlockTypes.IsKnown(type)));
    }

    [Fact]
    public void BlockSortKeys_rebalances_when_key_exceeds_threshold()
    {
        var pageId = Guid.CreateVersion7();
        var longKey = new string('0', SortKeys.RebalanceThreshold) + "1";
        var nextKey = new string('0', SortKeys.RebalanceThreshold) + "2";
        var first = Block.Create(pageId, null, BlockTypes.Paragraph, "{}", "", longKey);
        var second = Block.Create(pageId, null, BlockTypes.Paragraph, "{}", "", nextKey);
        var siblings = new[] { first, second };

        var middleKey = SortKeys.KeyForInsert(siblings, 1);

        Assert.True(string.CompareOrdinal(first.SortKey, middleKey) < 0);
        Assert.True(string.CompareOrdinal(middleKey, second.SortKey) < 0);
        Assert.True(middleKey.Length <= SortKeys.RebalanceThreshold);
    }
}
