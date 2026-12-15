using System.Reflection;

namespace SharpNote.Application.Tests;

public class AssemblyReferenceTests
{
    [Fact]
    public void Application_assembly_only_depends_on_domain_and_abstractions()
    {
        var assembly = Assembly.Load("SharpNote.Application");
        var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.Equal("SharpNote.Application", assembly.GetName().Name);
        Assert.Contains("SharpNote.Domain", references);
        Assert.DoesNotContain("SharpNote.Infrastructure", references);
        Assert.DoesNotContain("SharpNote.Host", references);
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Npgsql", StringComparison.Ordinal));
        Assert.DoesNotContain("OpenAI", references);
    }
}
