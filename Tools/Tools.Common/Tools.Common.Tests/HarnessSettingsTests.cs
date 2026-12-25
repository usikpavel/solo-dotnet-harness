using System.Text.Json;
using Tools.Common.Repo;
using TUnit.Assertions;
using TUnit.Core;

namespace Tools.Common.Tests;

[NotInParallel]
public sealed class HarnessSettingsTests
{
    [Test]
    public async Task Missing_File_Uses_Canonical_Default()
    {
        using var temp = new TempDirectory();

        var path = HarnessSettings.SolutionPath(temp.Path);

        await Assert.That(path)
            .IsEqualTo(Path.Combine(temp.Path, "Source Code", "Source Code.slnx"));
        await Assert.That(HarnessSettings.SourceRootPath(temp.Path))
            .IsEqualTo(Path.Combine(temp.Path, "Source Code"));
    }

    [Test]
    public async Task Relative_Path_Resolved_From_Root()
    {
        using var temp = new TempDirectory();
        temp.Write(
            HarnessSettings.RelativePath,
            """{ "solution": "src/Product.slnx" }""");

        var path = HarnessSettings.SolutionPath(temp.Path);

        await Assert.That(path).IsEqualTo(Path.Combine(temp.Path, "src", "Product.slnx"));
        await Assert.That(HarnessSettings.SourceRootPath(temp.Path))
            .IsEqualTo(Path.Combine(temp.Path, "src"));
    }

    [Test]
    public async Task Absolute_Path_Kept()
    {
        using var temp = new TempDirectory();
        var absolute = Path.Combine(temp.Path, "elsewhere", "Product.slnx");
        temp.Write(
            HarnessSettings.RelativePath,
            JsonSerializer.Serialize(new { solution = absolute }));

        var path = HarnessSettings.SolutionPath(temp.Path);

        await Assert.That(path).IsEqualTo(Path.GetFullPath(absolute));
    }

    [Test]
    public async Task Ports_Read_From_Harness_Json()
    {
        using var temp = new TempDirectory();
        temp.Write(
            HarnessSettings.RelativePath,
            """
            {
              "solution": "src/Product.slnx",
              "ports": { "issuesUi": 9180, "serenaProxy": 9181, "serenaFirst": 9182 }
            }
            """);

        var settings = HarnessSettings.Load(temp.Path);

        await Assert.That(settings.Ports).IsNotNull();
        await Assert.That(settings.Ports!.IssuesUi).IsEqualTo(9180);
        await Assert.That(settings.Ports.SerenaProxy).IsEqualTo(9181);
        await Assert.That(settings.Ports.SerenaFirst).IsEqualTo(9182);
    }

    [Test]
    public async Task Base_branch_read_from_harness_json()
    {
        using var temp = new TempDirectory();
        temp.Write(
            HarnessSettings.RelativePath,
            """
            {
              "solution": "src/Product.slnx",
              "baseBranch": "master"
            }
            """);

        var settings = HarnessSettings.Load(temp.Path);

        await Assert.That(settings.BaseBranch).IsEqualTo("master");
    }

    [Test]
    public async Task Empty_base_branch_throws()
    {
        using var temp = new TempDirectory();
        temp.Write(
            HarnessSettings.RelativePath,
            """{ "solution": "src/Product.slnx", "baseBranch": "" }""");

        var thrown = false;
        try
        {
            HarnessSettings.Load(temp.Path);
        }
        catch (InvalidOperationException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task Empty_Solution_Throws()
    {
        using var temp = new TempDirectory();
        temp.Write(HarnessSettings.RelativePath, "{}");

        var thrown = false;
        try
        {
            HarnessSettings.SolutionPath(temp.Path);
        }
        catch (InvalidOperationException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task Broken_Json_Throws()
    {
        using var temp = new TempDirectory();
        temp.Write(HarnessSettings.RelativePath, "{");

        var thrown = false;
        try
        {
            HarnessSettings.SolutionPath(temp.Path);
        }
        catch (InvalidOperationException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }

    [Test]
    public async Task Outside_Repo_Throws()
    {
        using var temp = new TempDirectory();
        var outside = Path.Combine(
            Path.GetTempPath(),
            "harness-outside-" + Guid.NewGuid().ToString("N"),
            "Product.slnx");
        temp.Write(
            HarnessSettings.RelativePath,
            JsonSerializer.Serialize(new { solution = outside }));

        var thrown = false;
        try
        {
            HarnessSettings.SolutionPath(temp.Path);
        }
        catch (InvalidOperationException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue();
    }
}
