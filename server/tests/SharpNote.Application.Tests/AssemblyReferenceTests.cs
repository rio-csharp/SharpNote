using System.Reflection;

namespace SharpNote.Application.Tests;

public class AssemblyReferenceTests
{
    [Fact]
    public void Application_assembly_is_referenced()
        => Assert.Equal("SharpNote.Application", Assembly.Load("SharpNote.Application").GetName().Name);
}
