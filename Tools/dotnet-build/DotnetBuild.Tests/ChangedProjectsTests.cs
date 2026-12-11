using DotnetBuild.Common;
using DotnetBuild.Features.Changed;
using Tools.Common.Commands;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

[NotInParallel]
public sealed class ChangedProjectsTests
{
    [Test]
    public async Task Finds_test_project_through_project_references()
    {
        var root = Directory.CreateTempSubdirectory("dotnet-build-changed-").FullName;
        try
        {
            var source = Path.Combine(root, "Source Code");
            var library = WriteProject(source, "Lib/Lib.csproj", []);
            var app = WriteProject(source, "App/App.csproj", [library]);
            var tests = WriteProject(source, "_Tests/Tests.App/Tests.App.csproj", [app]);
            var paths = new RepoPaths(Path.Combine(root, "Tools", "dotnet-build"), root, source);

            var affected = ChangedProjects.AffectedTests(paths, [library]);

            await Assert.That(affected.Count).IsEqualTo(1);
            await Assert.That(affected[0]).IsEqualTo(tests);
            await Assert.That(ChangedProjects.ListTests(paths).Count).IsEqualTo(1);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Configured_Solution_Outside_Source_Code_Marks_Whole_Solution()
    {
        var root = Directory.CreateTempSubdirectory("dotnet-build-changed-scope-").FullName;
        try
        {
            var init = await CommandRunner.RunAsync("git", ["init"], root, CancellationToken.None);
            await Assert.That(init.Succeeded).IsTrue();

            var source = Path.Combine(root, "Source Code");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(Path.Combine(root, ".solodotnetharness"));
            File.WriteAllText(
                Path.Combine(root, ".solodotnetharness", "harness.json"),
                """{ "solution": "src/Product.slnx" }""");

            var solution = Path.Combine(root, "src", "Product.slnx");
            Directory.CreateDirectory(Path.GetDirectoryName(solution)!);
            File.WriteAllText(solution, "<Solution />");

            var paths = new RepoPaths(Path.Combine(root, "Tools", "dotnet-build"), root, source);

            var result = await ChangedProjects.ResolveAsync(paths, "dev", CancellationToken.None);

            await Assert.That(result.WholeSolution).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task ListTests_Does_Not_Include_Tools_When_Source_Root_Is_Repo_Root()
    {
        var root = Directory.CreateTempSubdirectory("dotnet-build-list-tools-").FullName;
        try
        {
            var product = WriteProject(root, "src/Product.Tests/Product.Tests.csproj", []);
            WriteProject(root, "Tools/Some.Tests/Some.Tests.csproj", []);
            var paths = new RepoPaths(Path.Combine(root, "Tools", "dotnet-build"), root, root);

            var tests = ChangedProjects.ListTests(paths);

            await Assert.That(tests.Count).IsEqualTo(1);
            await Assert.That(tests[0]).IsEqualTo(product);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static string WriteProject(string source, string relativePath, IReadOnlyList<string> references)
    {
        var path = Path.Combine(source, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var items = string.Concat(references.Select(reference =>
        {
            var relative = Path.GetRelativePath(Path.GetDirectoryName(path)!, reference).Replace('\\', '/');
            return $"    <ProjectReference Include=\"{relative}\" />\n";
        }));

        File.WriteAllText(path,
            "<Project Sdk=\"Microsoft.NET.Sdk\">\n  <ItemGroup>\n" + items + "  </ItemGroup>\n</Project>\n");
        return Path.GetFullPath(path);
    }
}
