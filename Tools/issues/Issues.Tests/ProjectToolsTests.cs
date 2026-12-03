using System.Reflection;
using Issues.Features.Mcp;
using ModelContextProtocol.Server;
using TUnit.Assertions;
using TUnit.Core;

namespace Issues.Tests;

public sealed class ProjectToolsTests
{
    [Test]
    public async Task Registers_project_tools()
    {
        var names = typeof(ProjectTools)
            .GetMethods(BindingFlags.Public | BindingFlags.Instance)
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>()?.Name)
            .Where(name => name is not null)
            .ToArray();

        await Assert.That(names).Contains("project_status");
        await Assert.That(names).Contains("project_worktree_status");
        await Assert.That(names).Contains("project_check");
        await Assert.That(names).Contains("project_build");
        await Assert.That(names).Contains("project_test");
    }
}
