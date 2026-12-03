using ExportGithub.Features.Export;
using TUnit.Assertions;
using TUnit.Core;

namespace ExportGithub.Tests;

public sealed class ExportPathsTests
{
    [Test]
    public async Task Default_Out_Is_Sibling_Of_Repository()
    {
        var path = ExportPaths.DefaultOutPath(@"D:\publish\solo-dotnet-harness");

        await Assert.That(path).IsEqualTo(@"D:\publish\solo-dotnet-harness export-to-github");
    }

    [Test]
    public async Task Default_Out_Ignores_Trailing_Separator()
    {
        var path = ExportPaths.DefaultOutPath(@"D:\publish\solo-dotnet-harness\");

        await Assert.That(path).IsEqualTo(@"D:\publish\solo-dotnet-harness export-to-github");
    }

    [Test]
    public async Task Default_Out_Is_Next_To_Main_Repository_From_Worktree()
    {
        using var fixture = new ExportFixture();
        var repository = await fixture.CreateRepositoryAsync();
        var worktree = Path.Combine(fixture.Root, "worktree");
        await ExportFixture.GitAsync(repository, "worktree", "add", worktree, "-b", "task");

        var outPath = await ExportPaths.DefaultOutPathAsync(worktree, CancellationToken.None);

        await Assert.That(outPath).IsEqualTo(repository + " export-to-github");
    }
}
