using SharpNote.Application.Notebooks;
using SharpNote.Domain.Notebooks;

namespace SharpNote.Application.Tests.Common;

public class EnumNameMappingTests
{
    [Fact]
    public void Undefined_enum_values_throw_ArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NotebookAccessNames.ToName((NotebookAccessKind)999));
        Assert.Throws<ArgumentOutOfRangeException>(() => NotebookVisibilityNames.ToName((NotebookVisibility)999));
    }
}
