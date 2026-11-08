using SharpNote.Domain.Primitives;

namespace SharpNote.Domain.Tests.Primitives;

public class EntityTests
{
    [Fact]
    public void Entities_of_the_same_type_with_the_same_id_are_equal()
    {
        var id = Guid.NewGuid();
        var first = new First(id);
        var second = new First(id);

        Assert.Equal(first, second);
        Assert.True(first == second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void Entities_with_different_ids_are_not_equal()
    {
        var first = new First(Guid.NewGuid());
        var second = new First(Guid.NewGuid());

        Assert.NotEqual(first, second);
        Assert.True(first != second);
    }

    [Fact]
    public void Entities_of_different_types_are_not_equal_even_with_the_same_id()
    {
        var id = Guid.NewGuid();
        Entity first = new First(id);
        Entity second = new Second(id);

        Assert.NotEqual(first, second);
        Assert.True(first != second);
    }

    [Fact]
    public void Null_compares_equal_to_null_and_not_to_an_instance()
    {
        First? nothing = null;
        var instance = new First(Guid.NewGuid());

        Assert.True(nothing == null);
        Assert.True(instance != nothing);
        Assert.False(instance == nothing);
    }

    private sealed class First(Guid id) : Entity(id);

    private sealed class Second(Guid id) : Entity(id);
}
