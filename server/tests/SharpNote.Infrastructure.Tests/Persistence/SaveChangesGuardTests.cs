using System.Text.RegularExpressions;

namespace SharpNote.Infrastructure.Tests.Persistence;

public partial class SaveChangesGuardTests
{
    [Fact]
    public void Only_UnitOfWork_calls_DbContext_SaveChanges_directly()
    {
        var serverRoot = FindServerRoot();
        var srcDir = Path.Combine(serverRoot, "src");
        var offenders = new List<string>();

        foreach (var file in Directory.EnumerateFiles(srcDir, "*.cs", SearchOption.AllDirectories))
        {
            if (
                file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)
                || file.Contains(
                    $"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}",
                    StringComparison.OrdinalIgnoreCase
                )
            )
            {
                continue;
            }

            if (Path.GetFileName(file).Equals("UnitOfWork.cs", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var content = File.ReadAllText(file);
            if (DirectDbContextSavePattern().IsMatch(content))
            {
                offenders.Add(Path.GetRelativePath(serverRoot, file));
            }
        }

        Assert.Empty(offenders);
    }

    private static string FindServerRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "SharpNote.slnx")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate server root containing SharpNote.slnx.");
    }

    [GeneratedRegex(@"\bdbContext\.SaveChanges(Async)?\s*\(")]
    private static partial Regex DirectDbContextSavePattern();
}
