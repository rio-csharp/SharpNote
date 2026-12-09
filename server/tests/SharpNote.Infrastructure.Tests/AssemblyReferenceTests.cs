using System.Reflection;

namespace SharpNote.Infrastructure.Tests;

public class AssemblyReferenceTests
{
    [Fact]
    public void Infrastructure_assembly_is_referenced() =>
        Assert.Equal("SharpNote.Infrastructure", Assembly.Load("SharpNote.Infrastructure").GetName().Name);
}
