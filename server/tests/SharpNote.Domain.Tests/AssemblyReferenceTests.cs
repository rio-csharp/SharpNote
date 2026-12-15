using System.Reflection;

namespace SharpNote.Domain.Tests;

public class AssemblyReferenceTests
{
    [Fact]
    public void Domain_assembly_has_no_outer_layer_or_framework_dependencies()
    {
        var assembly = Assembly.Load("SharpNote.Domain");
        var references = assembly.GetReferencedAssemblies().Select(reference => reference.Name!).ToArray();

        Assert.Equal("SharpNote.Domain", assembly.GetName().Name);
        Assert.DoesNotContain(references, name => name.StartsWith("SharpNote.", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Microsoft.Extensions.", StringComparison.Ordinal));
        Assert.DoesNotContain(references, name => name.StartsWith("Npgsql", StringComparison.Ordinal));
    }
}
