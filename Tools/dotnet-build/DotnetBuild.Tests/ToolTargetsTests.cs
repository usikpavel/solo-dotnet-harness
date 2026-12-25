using DotnetBuild.Common;
using DotnetBuild.Features.Build;
using TUnit.Assertions;
using TUnit.Core;

namespace DotnetBuild.Tests;

/// <summary>Проекты `Tools/**` собирает их `run.cmd`, а `dotnet-build` отказывает (задача `196`).</summary>
public sealed class ToolTargetsTests
{
    [Test]
    public async Task Tool_project_refused_and_points_to_run_cmd()
    {
        var refusal = ToolTargets.Refusal(Paths(), @"C:\repo\Tools\issues\Issues\Issues.csproj");

        await Assert.That(refusal).IsNotNull();
        await Assert.That(refusal ?? "").Contains("Tools\\issues\\run.cmd");
    }

    [Test]
    public async Task Tests_project_of_tool_is_allowed()
    {
        var refusal = ToolTargets.Refusal(Paths(), @"C:\repo\Tools\issues\Issues.Tests\Issues.Tests.csproj");

        await Assert.That(refusal).IsNull();
    }

    [Test]
    public async Task Project_outside_tools_is_allowed()
    {
        var refusal = ToolTargets.Refusal(Paths(), @"C:\repo\Source Code\SingleBroker.Input\SingleBroker.Input.csproj");

        await Assert.That(refusal).IsNull();
    }

    static RepoPaths Paths() =>
        new(@"C:\repo\Tools\dotnet-build", @"C:\repo", @"C:\repo\Source Code");
}
