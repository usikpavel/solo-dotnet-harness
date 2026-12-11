using DotnetBuild.Common;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

[NotInParallel]
public sealed class RepoPathsTests
{
    [Test]
    public async Task Solution_Defaults_To_Canonical_Path()
    {
        var root = TempRoot();
        try
        {
            var paths = Paths(root);

            await Assert.That(paths.Solution)
                .IsEqualTo(Path.Combine(root, "Source Code", "Source Code.slnx"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Solution_Reads_Harness_Json()
    {
        var root = TempRoot();
        try
        {
            File.WriteAllText(
                Path.Combine(root, ".solodotnetharness", "harness.json"),
                """{ "solution": "src/Product.slnx" }""");
            var paths = Paths(root);

            await Assert.That(paths.Solution)
                .IsEqualTo(Path.Combine(root, "src", "Product.slnx"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static RepoPaths Paths(string root) =>
        new(Path.Combine(root, "Tools", "dotnet-build"), root, Path.Combine(root, "Source Code"));

    static string TempRoot()
    {
        var root = Directory.CreateTempSubdirectory("dotnet-build-paths-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "Source Code"));
        Directory.CreateDirectory(Path.Combine(root, ".solodotnetharness"));
        return root;
    }
}
