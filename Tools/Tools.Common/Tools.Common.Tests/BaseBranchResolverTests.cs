using Tools.Common.Repo;
using TUnit.Assertions;
using TUnit.Core;

namespace Tools.Common.Tests;

[NotInParallel]
public sealed class BaseBranchResolverTests
{
    [Test]
    public async Task Explicit_base_wins_over_harness_json()
    {
        using var temp = new TempDirectory();
        temp.Write(
            HarnessSettings.RelativePath,
            """{ "solution": "src/Product.slnx", "baseBranch": "master" }""");

        var branch = BaseBranchResolver.Resolve(temp.Path, "release");

        await Assert.That(branch).IsEqualTo("release");
    }

    [Test]
    public async Task Harness_base_branch_used_when_explicit_is_missing()
    {
        using var temp = new TempDirectory();
        temp.Write(
            HarnessSettings.RelativePath,
            """{ "solution": "src/Product.slnx", "baseBranch": "master" }""");

        var branch = BaseBranchResolver.Resolve(temp.Path, null);

        await Assert.That(branch).IsEqualTo("master");
    }

    [Test]
    public async Task Missing_file_falls_back_to_dev()
    {
        using var temp = new TempDirectory();

        var branch = BaseBranchResolver.Resolve(temp.Path, null);

        await Assert.That(branch).IsEqualTo("dev");
    }

    [Test]
    public async Task Missing_field_falls_back_to_dev()
    {
        using var temp = new TempDirectory();
        temp.Write(HarnessSettings.RelativePath, """{ "solution": "src/Product.slnx" }""");

        var branch = BaseBranchResolver.Resolve(temp.Path, null);

        await Assert.That(branch).IsEqualTo("dev");
    }

    [Test]
    public async Task Blank_explicit_base_falls_back_to_harness_json()
    {
        using var temp = new TempDirectory();
        temp.Write(
            HarnessSettings.RelativePath,
            """{ "solution": "src/Product.slnx", "baseBranch": "master" }""");

        var branch = BaseBranchResolver.Resolve(temp.Path, "  ");

        await Assert.That(branch).IsEqualTo("master");
    }
}
