using SharpNote.Application.Notebooks;
using SharpNote.Application.Pages;
using SharpNote.Domain.Notebooks;
using SharpNote.Domain.Pages;

namespace SharpNote.Application.Tests.Common;

public class EnumNameMappingTests
{
    [Fact]
    public void Undefined_enum_values_throw_ArgumentOutOfRangeException()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => NotebookAccessNames.ToName((NotebookAccessKind)999));
        Assert.Throws<ArgumentOutOfRangeException>(() => NotebookRoleNames.ToName((NotebookRole)999));
        Assert.Throws<ArgumentOutOfRangeException>(() => NotebookVisibilityNames.ToName((NotebookVisibility)999));
        Assert.Throws<ArgumentOutOfRangeException>(() => PageKindNames.ToName((PageKind)999));
    }
}
