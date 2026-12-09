using System.Text.Json;

namespace SharpNote.Infrastructure.Tests;

// The direct Pkcs reference in SharpNote.Infrastructure.csproj patches CVE-2026-84008 and
// CVE-2026-70162, which reach this project transitively through Microsoft.Data.SqlClient.
// This test fails once that dependency is itself patched, which is the moment the pin and
// this file can go.
public class TransitiveDependencyAuditTests
{
    private const string Package = "System.Security.Cryptography.Pkcs";
    private const string Consumer = "Microsoft.Data.SqlClient";

    [Fact]
    public void The_pkcs_pin_is_still_needed_because_its_consumer_declares_a_vulnerable_version()
    {
        var declared = DeclaredVersionOf(Package, Consumer);

        Assert.True(
            IsVulnerable(declared),
            $"'{Consumer}' now declares {Package} {declared}, which already contains the fix. "
                + $"Remove the direct {Package} reference from SharpNote.Infrastructure.csproj and delete this test."
        );
    }

    // Patched releases per the advisories: 8.0.2, 9.0.21, 10.0.13 and 11.0.0-rc.2.
    private static bool IsVulnerable(Version version) =>
        version.Major switch
        {
            <= 7 => true,
            8 => version < new Version(8, 0, 2),
            9 => version < new Version(9, 0, 21),
            10 => version < new Version(10, 0, 13),
            _ => false,
        };

    private static Version DeclaredVersionOf(string package, string consumer)
    {
        using var assets = ReadAssets();

        foreach (var target in assets.RootElement.GetProperty("targets").EnumerateObject())
        {
            foreach (var entry in target.Value.EnumerateObject())
            {
                if (!entry.Name.StartsWith($"{consumer}/", StringComparison.Ordinal))
                {
                    continue;
                }

                if (!entry.Value.TryGetProperty("dependencies", out var dependencies))
                {
                    continue;
                }

                if (!dependencies.TryGetProperty(package, out var declared) || declared.GetString() is not { } range)
                {
                    continue;
                }

                return ParseMinimumVersion(range);
            }
        }

        throw new InvalidOperationException($"'{consumer}' no longer depends on '{package}'. Update or delete this test.");
    }

    private static Version ParseMinimumVersion(string range) => Version.Parse(range.Trim('[', ']', '(', ')', ' ').Split(',')[0]);

    private static JsonDocument ReadAssets()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "obj", "project.assets.json");

            if (File.Exists(candidate))
            {
                return JsonDocument.Parse(File.ReadAllBytes(candidate));
            }
        }

        throw new FileNotFoundException("obj/project.assets.json was not found above the test output directory.");
    }
}
