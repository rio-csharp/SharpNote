using System.Reflection;

namespace SharpNote.Infrastructure.Tests;

public class AssemblyReferenceTests
{
    [Fact]
    public void Infrastructure_assembly_does_not_depend_on_host_or_aspnetcore()
    {
        var assembly = Assembly.Load("SharpNote.Infrastructure");
        var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.Equal("SharpNote.Infrastructure", assembly.GetName().Name);
        Assert.Contains("SharpNote.Application", references);
        Assert.DoesNotContain("SharpNote.Host", references);
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
    }
}
