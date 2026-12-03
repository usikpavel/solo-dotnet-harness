using DotnetBuild.Common;
using DotnetBuild.Features.Build;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

[NotInParallel]
public sealed class TargetResolverTests
{
    [Test]
    public async Task Resolves_Project_By_Name()
    {
        var root = TempTree();
        try
        {
            var project = CreateProject(root, "SingleBroker.Input");
            var paths = Paths(root);

            await Assert.That(TargetResolver.ResolveOne(paths, "SingleBroker.Input")).IsEqualTo(project);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Resolves_Project_By_FilePath()
    {
        var root = TempTree();
        try
        {
            var project = CreateProject(root, "SingleBroker.Input");
            var file = Path.Combine(Path.GetDirectoryName(project)!, "Types", "Thing.cs");
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, "// test file");
            var paths = Paths(root);

            await Assert.That(TargetResolver.ResolveOne(paths, file)).IsEqualTo(project);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Empty_Targets_Give_Whole_Solution()
    {
        var root = TempTree();
        try
        {
            var paths = Paths(root);

            var resolved = TargetResolver.Resolve(paths, []);

            await Assert.That(resolved.Count).IsEqualTo(1);
            await Assert.That(resolved[0]).IsEqualTo(paths.Solution);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Unknown_Target_Throws()
    {
        var root = TempTree();
        try
        {
            var paths = Paths(root);
            var thrown = false;

            try
            {
                TargetResolver.ResolveOne(paths, "NoSuchProject");
            }
            catch (InvalidOperationException)
            {
                thrown = true;
            }

            await Assert.That(thrown).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Test]
    public async Task Does_Not_Resolve_Tools_Project_When_Source_Root_Is_Repo_Root()
    {
        var root = TempTree();
        try
        {
            var toolsProject = Path.Combine(root, "Tools", "Some", "Some.csproj");
            Directory.CreateDirectory(Path.GetDirectoryName(toolsProject)!);
            File.WriteAllText(toolsProject, "<!-- test project -->");
            var paths = new RepoPaths(Path.Combine(root, "Tools", "dotnet-build"), root, root);

            var thrown = false;
            try
            {
                TargetResolver.ResolveOne(paths, "Some");
            }
            catch (InvalidOperationException)
            {
                thrown = true;
            }

            await Assert.That(thrown).IsTrue();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    static RepoPaths Paths(string root) =>
        new(Path.Combine(root, "Tools", "dotnet-build"), root, Path.Combine(root, "Source Code"));

    static string TempTree()
    {
        var root = Directory.CreateTempSubdirectory("dotnet-build-").FullName;
        Directory.CreateDirectory(Path.Combine(root, "Source Code"));
        return root;
    }

    static string CreateProject(string root, string name)
    {
        var directory = Path.Combine(root, "Source Code", name);
        Directory.CreateDirectory(directory);

        var project = Path.Combine(directory, name + ".csproj");
        File.WriteAllText(project, "<!-- test project -->");
        return project;
    }
}
