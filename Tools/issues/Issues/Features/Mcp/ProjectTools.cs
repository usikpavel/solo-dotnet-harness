using System.ComponentModel;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Server;
using Tools.Common.Commands;

namespace Issues.Features.Mcp;

/// <summary>
/// MCP-инструменты состояния проекта: вызывают CLI `Tools/`, а не повторяют их логику.
/// Read-only набор: сборка, тесты и проверки не меняют исходники (пишут только `bin/` и `TestResults/`).
/// </summary>
[McpServerToolType]
public sealed class ProjectTools(IssuesMcpContext context, ILogger<ProjectTools> logger)
{
    [McpServerTool(Name = "project_status")]
    [Description("Состояние проекта одной командой: очереди Issues, деревья задач, Serena, предупреждения.")]
    public Task<string> Status()
        => RunAsync("status", ["--json"]);

    [McpServerTool(Name = "project_worktree_status")]
    [Description("Рабочие деревья и инстансы Serena; с номером — только дерево задачи.")]
    public Task<string> WorktreeStatus(
        [Description("Номер задачи: 199. Без номера — все деревья.")] string? number = null)
        => RunAsync("worktree", number is null ? ["status", "--json"] : ["status", number, "--json"]);

    [McpServerTool(Name = "project_check")]
    [Description("Проверки правил: ссылки, переводы строк, шапки, нормы, свежесть инструментов.")]
    public Task<string> Check(
        [Description("Только изменённые файлы (по умолчанию true).")] bool changed = true)
        => RunAsync("check", changed ? ["--changed"] : []);

    [McpServerTool(Name = "project_build")]
    [Description("Сборка решения: только затронутое (по умолчанию) или указанная цель.")]
    public Task<string> Build(
        [Description("Только затронутые проекты (по умолчанию true).")] bool changed = true,
        [Description("Проект или файл, если changed = false.")] string? target = null)
        => RunAsync("dotnet-build", BuildArguments("build", changed, target));

    [McpServerTool(Name = "project_test")]
    [Description("Тесты решения: затронутые (по умолчанию) или конкретный тестовый проект.")]
    public Task<string> Test(
        [Description("Только затронутые тестовые проекты (по умолчанию true).")] bool changed = true,
        [Description("Тестовый проект, если changed = false.")] string? target = null)
        => RunAsync("dotnet-build", BuildArguments("test", changed, target));

    static IReadOnlyList<string> BuildArguments(string command, bool changed, string? target)
        => changed || string.IsNullOrWhiteSpace(target)
            ? [command, "--changed"]
            : [command, target];

    async Task<string> RunAsync(string tool, IReadOnlyList<string> arguments)
    {
        logger.LogInformation("{Tool} {Arguments}", tool, string.Join(' ', arguments));

        var result = await CommandRunner.RunToolAsync(
            Path.Combine(context.RepoRoot, "Tools", tool),
            arguments,
            CancellationToken.None);

        var text = Format(result);
        logger.LogInformation("{Tool}: exit {ExitCode}", tool, result.ExitCode);
        return text;
    }

    static string Format(ToolResult result)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(result.StandardOutput))
            parts.Add(result.StandardOutput.TrimEnd());
        if (!string.IsNullOrWhiteSpace(result.StandardError))
            parts.Add($"stderr: {result.StandardError.TrimEnd()}");
        if (result.ExitCode != 0)
            parts.Add($"exit: {result.ExitCode}");
        return string.Join(Environment.NewLine, parts);
    }
}
