using System.Reflection;

namespace SharpNote.Host.Tests;

public class AssemblyReferenceTests
{
    [Fact]
    public void Host_assembly_is_referenced()
        => Assert.Equal("SharpNote.Host", Assembly.Load("SharpNote.Host").GetName().Name);
}
