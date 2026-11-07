using System.Reflection;

namespace SharpNote.Domain.Tests;

public class AssemblyReferenceTests
{
    [Fact]
    public void Domain_assembly_is_referenced()
        => Assert.Equal("SharpNote.Domain", Assembly.Load("SharpNote.Domain").GetName().Name);
}
