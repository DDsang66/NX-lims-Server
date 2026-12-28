using Xunit;

namespace OdmNx.Host.Infrastructure.Tests;

public sealed class ArchitectureBoundaryTests
{
    [Fact]
    public void LegacyWebHost_DoesNotReferenceCoreOrHostOutsideAdapterBoundary()
    {
        var repoRoot = FindRepoRoot();
        var legacySourceRoot = Path.Combine(repoRoot, "src");
        var allowedHostPaths = new[]
        {
            "Program.cs",
            "src/Application/Service/OdmNxAdapter/",
            "src/Application/Service/OdmNxShell/",
            "src/Web API/OdmNx/"
        };

        var violations = new List<string>();
        var legacyFiles = new List<string> { Path.Combine(repoRoot, "Program.cs") };
        legacyFiles.AddRange(EnumerateSourceFiles(legacySourceRoot));
        foreach (var file in legacyFiles)
        {
            var relative = Normalize(Path.GetRelativePath(repoRoot, file));
            var content = File.ReadAllText(file);

            if (content.Contains("OdmNx.ParamEngine", StringComparison.Ordinal))
                violations.Add($"{relative}: references OdmNx.ParamEngine directly.");

            if (content.Contains("OdmNx.Host.", StringComparison.Ordinal) &&
                !allowedHostPaths.Any(prefix => relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)))
            {
                violations.Add($"{relative}: references OdmNx.Host outside allowed adapter/composition paths.");
            }
        }

        var projectFile = Path.Combine(repoRoot, "NX-lims Softlines Command System.csproj");
        var projectContent = File.ReadAllText(projectFile);
        foreach (var forbidden in new[]
                 {
                     "ParamEngine.Core.csproj",
                     "ParamEngine.Application.csproj",
                     "ParamEngine.Infrastructure.csproj"
                 })
        {
            if (projectContent.Contains(forbidden, StringComparison.OrdinalIgnoreCase))
                violations.Add($"NX-lims Softlines Command System.csproj: still references {forbidden}.");
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
        Assert.True(Directory.Exists(legacySourceRoot));
    }

    [Fact]
    public void HostLayers_DoNotReferenceLegacyWebHostNamespaces()
    {
        var repoRoot = FindRepoRoot();
        var hostRoot = Path.Combine(repoRoot, "ODM-NX Host", "src");
        var violations = new List<string>();

        foreach (var file in EnumerateSourceFiles(hostRoot))
        {
            var content = File.ReadAllText(file);
            if (content.Contains("NX_lims_Softlines", StringComparison.Ordinal))
            {
                var relative = Normalize(Path.GetRelativePath(repoRoot, file));
                violations.Add($"{relative}: Host layer references legacy NX-lims namespace.");
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    private static string FindRepoRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "NX-lims Softlines Command System.csproj")))
                return current.FullName;
            current = current.Parent;
        }

        throw new InvalidOperationException("Repository root could not be located from test output directory.");
    }

    private static IEnumerable<string> EnumerateSourceFiles(string root)
    {
        if (!Directory.Exists(root))
            return Array.Empty<string>();

        return Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories)
            .Where(file =>
                !file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase) &&
                !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
    }

    private static string Normalize(string path) => path.Replace('\\', '/');
}
