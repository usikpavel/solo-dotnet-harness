// Copyright © 2026 Usik Pavel
using Microsoft.Extensions.Logging.Abstractions;
using Serena.Core.Agent;
using Serena.Core.Config;
using Serena.Core.Tools;
using Serena.Lsp.LanguageServers;

namespace Serena.Core.Tests;

/// <summary>
/// Covers <see cref="GetDiagnosticsForFileTool"/> — the tool upstream Serena.DotNet does not ship.
/// The language-server path itself is exercised end-to-end through the proxy; here the
/// argument contract and the fail-fast behaviour are pinned.
/// </summary>
public class DiagnosticsToolTests
{
    [Fact]
    public void Name_IsGetDiagnosticsForFile()
    {
        Assert.Equal("get_diagnostics_for_file", CreateTool().Name);
    }

    [Fact]
    public void Parameters_MatchTheOraiosSchema()
    {
        var names = CreateTool().Parameters.Select(parameter => parameter.Name).ToList();

        Assert.Equal(
            ["relative_path", "start_line", "end_line", "min_severity", "timeout_seconds", "max_answer_chars"],
            names);
    }

    [Fact]
    public async Task MissingRelativePath_IsRejected()
    {
        var result = await ExecuteAsync(new Dictionary<string, object?>());

        Assert.Equal("relative_path is required", result);
    }

    [Theory]
    [InlineData("min_severity", 5, "min_severity must be 1..4 (1=Error, 2=Warning, 3=Information, 4=Hint)")]
    [InlineData("timeout_seconds", 0, "timeout_seconds must be 1..600")]
    [InlineData("start_line", -1, "start_line must be 0 or greater")]
    public async Task InvalidArguments_AreRejected(string argumentName, int value, string expected)
    {
        var arguments = new Dictionary<string, object?>
        {
            ["relative_path"] = "Any.cs",
            [argumentName] = value,
        };

        Assert.Equal(expected, await ExecuteAsync(arguments));
    }

    [Fact]
    public async Task WithoutActiveProject_ReportsItInsteadOfThrowing()
    {
        var arguments = new Dictionary<string, object?> { ["relative_path"] = "Any.cs" };

        var result = await ExecuteAsync(arguments);

        Assert.Contains("No active project", result);
    }

    private static GetDiagnosticsForFileTool CreateTool() =>
        new(CreateContext());

    private static Task<string> ExecuteAsync(IReadOnlyDictionary<string, object?> arguments) =>
        CreateTool().ExecuteAsync(arguments);

    private static AgentToolContext CreateContext()
    {
        var loggerFactory = NullLoggerFactory.Instance;
        var config = new SerenaConfig(NullLogger<SerenaConfig>.Instance);
        var agent = new SerenaAgent(config, new LanguageServerRegistry(), loggerFactory);
        agent.SetToolRegistry(new ToolRegistry());

        return new AgentToolContext(agent, loggerFactory);
    }
}
