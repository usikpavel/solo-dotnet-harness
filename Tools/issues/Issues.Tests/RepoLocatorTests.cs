using TUnit.Assertions;
using TUnit.Core;
using Tools.Common.Repo;

namespace Issues.Tests;

[NotInParallel]
public sealed class RepoLocatorTests
{
    [Test]
    public async Task Finds_Root_Above_Start()
    {
        using var repo = new TempRepo();
        repo.Write("AGENTS.md", "# инструкции");
        var nested = Path.Combine(repo.Root, "Issues", "In Progress", "181");
        Directory.CreateDirectory(nested);

        await Assert.That(RepoLocator.Find(nested)).IsEqualTo(repo.Root);
    }

    [Test]
    public async Task Start_Without_Agents_Returns_Null()
    {
        using var repo = new TempRepo();

        await Assert.That(RepoLocator.Find(repo.Root)).IsNull();
    }

    [Test]
    public async Task Nearby_Defaults_To_Current_Directory()
    {
        var previous = Directory.GetCurrentDirectory();
        using var repo = new TempRepo();
        repo.Write("AGENTS.md", "# инструкции");
        try
        {
            Directory.SetCurrentDirectory(repo.Root);

            await Assert.That(RepoLocator.FindNearby()).IsEqualTo(repo.Root);
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
        }
    }

    [Test]
    public async Task Nearby_Falls_Back_To_Executable_Directory()
    {
        var previous = Directory.GetCurrentDirectory();
        using var repo = new TempRepo();
        try
        {
            Directory.SetCurrentDirectory(repo.Root);

            var root = RepoLocator.FindNearby();

            await Assert.That(root).IsNotNull();
            await Assert.That(File.Exists(Path.Combine(root, "AGENTS.md"))).IsTrue();
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
        }
    }

    [Test]
    public async Task Resolve_Ignores_Current_Directory_And_Uses_Exe_Directory()
    {
        var previous = Directory.GetCurrentDirectory();
        using var executableTree = new TempRepo();
        using var currentTree = new TempRepo();
        executableTree.Write("AGENTS.md", "# инструменты");
        currentTree.Write("AGENTS.md", "# основное дерево");
        try
        {
            Directory.SetCurrentDirectory(currentTree.Root);

            var root = RepoLocator.Resolve(
                null,
                Path.Combine(executableTree.Root, "Tools", "issues", "Issues", "bin", "Release", "net10.0"));

            await Assert.That(root).IsEqualTo(executableTree.Root);
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
        }
    }

    [Test]
    public async Task Resolve_Prefers_Explicit_Repo()
    {
        using var executableTree = new TempRepo();
        using var explicitTree = new TempRepo();
        executableTree.Write("AGENTS.md", "# инструменты");

        var root = RepoLocator.Resolve(explicitTree.Root, executableTree.Root);

        await Assert.That(root).IsEqualTo(Path.GetFullPath(explicitTree.Root));
    }
}
