using System.Management;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Tools.Common.Commands;
using Tools.Common.Text;
using Tools.Harness;

namespace Status.Features.Report;

/// <summary>Итог сбора: отчёт либо признак сбоя одного из инструментов.</summary>
public sealed record CollectionResult(StatusReport? Report, bool Failed);

/// <summary>
/// Собирает состояние из `issues status --json` и `worktree status --json` и добавляет предупреждения.
/// Своей логики очередей и деревьев здесь нет: источники — сами инструменты.
/// </summary>
public static class StatusCollector
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static async Task<CollectionResult> CollectAsync(
        string repoRoot,
        string baseBranch,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var issuesResult = await HarnessToolRunner.RunToolAsync(
            Path.Combine(repoRoot, "Tools", "issues"),
            ["status", "--json", "--base", baseBranch, "--repo", repoRoot],
            cancellationToken,
            build: true);
        if (issuesResult.ExitCode != 0)
        {
            logger.LogError("issues status: {Error}", ErrorText(issuesResult));
            return new CollectionResult(null, true);
        }

        var worktreesResult = await HarnessToolRunner.RunToolAsync(
            Path.Combine(repoRoot, "Tools", "worktree"),
            ["status", "--json", "--base", baseBranch, "--repo", repoRoot],
            cancellationToken,
            build: true);
        if (worktreesResult.ExitCode != 0)
        {
            logger.LogError("worktree status: {Error}", ErrorText(worktreesResult));
            return new CollectionResult(null, true);
        }

        var issues = Deserialize<IssuesStatusDto>(issuesResult.StandardOutput);
        var worktrees = Deserialize<WorktreeStatusDto>(worktreesResult.StandardOutput);
        if (issues is null || worktrees is null)
        {
            logger.LogError("не удалось разобрать JSON инструментов (issues={Issues}, worktree={Worktree})",
                issues is not null, worktrees is not null);
            return new CollectionResult(null, true);
        }

        return new CollectionResult(
            new StatusReport(
                repoRoot,
                baseBranch,
                issues.CurrentBranch,
                issues,
                worktrees,
                ReadProxies(),
                BuildWarnings(issues, worktrees)),
            false);
    }

    /// <summary>Сводка по одной задаче: `issues find`, `issues status` и `worktree status` за одного вызова.</summary>
    public static async Task<(TaskStatusDto? Task, bool Failed)> CollectTaskAsync(
        string repoRoot,
        string baseBranch,
        string number,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        var findResult = await HarnessToolRunner.RunToolAsync(
            Path.Combine(repoRoot, "Tools", "issues"),
            ["find", number, "--json", "--repo", repoRoot],
            cancellationToken,
            build: true);
        if (findResult.ExitCode != 0)
        {
            logger.LogError("issues find: {Error}", ErrorText(findResult));
            return (null, true);
        }

        var found = Deserialize<List<IssueFoundDto>>(findResult.StandardOutput);
        if (found is not { Count: > 0 })
        {
            logger.LogError("задача {Number} не найдена", number);
            return (null, true);
        }

        var issue = SelectIssue(found);
        var copies = found
            .OrderByDescending(item => QueueAdvance(item.Queue))
            .ThenBy(item => IsDefault(item) ? 0 : 1)
            .ThenBy(item => item.TreeId, StringComparer.Ordinal)
            .ThenBy(item => item.RelativePath, StringComparer.Ordinal)
            .Select(item => new TaskCopyDto(item.TreeId, item.Queue, item.Path))
            .ToList();

        var issuesResult = await HarnessToolRunner.RunToolAsync(
            Path.Combine(repoRoot, "Tools", "issues"),
            ["status", "--json", "--base", baseBranch, "--repo", repoRoot],
            cancellationToken,
            build: true);
        var worktreesResult = await HarnessToolRunner.RunToolAsync(
            Path.Combine(repoRoot, "Tools", "worktree"),
            ["status", "--json", "--base", baseBranch, "--repo", repoRoot],
            cancellationToken,
            build: true);
        if (issuesResult.ExitCode != 0 || worktreesResult.ExitCode != 0)
        {
            logger.LogError(
                "источники сводки вернули ошибку: issues={Issues}, worktree={Worktree}",
                issuesResult.ExitCode,
                worktreesResult.ExitCode);
            return (null, true);
        }

        var issues = Deserialize<IssuesStatusDto>(issuesResult.StandardOutput);
        var worktrees = Deserialize<WorktreeStatusDto>(worktreesResult.StandardOutput);
        if (issues is null || worktrees is null)
        {
            logger.LogError(
                "не удалось разобрать JSON инструментов (issues={Issues}, worktree={Worktree})",
                issues is not null,
                worktrees is not null);
            return (null, true);
        }

        var baseNumber = int.TryParse(number.Split('.')[0], out var parsed) ? parsed : 0;
        var tree = worktrees.Worktrees.FirstOrDefault(item => item.IssueNumber == baseNumber);
        var group = issues.InProgress
            .Concat(issues.Review)
            .FirstOrDefault(item => item.Number == baseNumber);

        return (new TaskStatusDto(
            issue.Id,
            issue.Queue,
            issue.RelativePath,
            tree?.Path,
            tree?.Branch,
            tree?.Ahead,
            tree?.Behind,
            group?.Merged ?? false,
            group?.Ready ?? false,
            copies,
            NextAction(issue.Queue, group?.Ready ?? false, tree?.Path, issue.TreeId, number)), false);
    }

    /// <summary>Следующее действие по очереди задачи и признаку готовности.</summary>
    public static string NextAction(string queue, bool ready, string? tree, string treeId, string number)
    {
        var treeName = tree is null
            ? "<дерево>"
            : Path.GetFileName(Path.TrimEndingDirectorySeparator(tree));
        return queue switch
        {
            "In Progress" when ready => $"сдать: Tools\\issues\\run.cmd review {number} --tree {treeName}",
            "In Progress" => "работа идёт: закончить слайс, затем issues review",
            "Review" when tree is null =>
                $"ждёт ревью автора; после ревью — Tools\\issues\\run.cmd move {number} --tree {treeId} --to Done",
            "Review" => $"ждёт ревью автора; после ревью — Tools\\worktree\\run.cmd accept {number} --done",
            "Done" => "задача закрыта",
            _ => $"взять в работу: Tools\\worktree\\run.cmd start {number}",
        };
    }

    /// <summary>
    /// Основное дерево важнее копий из других деревьев, кроме случая, когда там задача ещё в Backlog:
    /// тогда актуальнее рабочая копия (In Progress/Review/Done).
    /// </summary>
    public static IssueFoundDto SelectIssue(IReadOnlyList<IssueFoundDto> found)
    {
        var defaultIssue = found.FirstOrDefault(IsDefault);
        if (defaultIssue is not null && defaultIssue.Queue != "Backlog")
            return defaultIssue;

        return found
            .OrderByDescending(item => QueueAdvance(item.Queue))
            .ThenBy(item => IsDefault(item) ? 0 : 1)
            .ThenBy(item => item.TreeId, StringComparer.Ordinal)
            .ThenBy(item => item.RelativePath, StringComparer.Ordinal)
            .First();
    }

    static bool IsDefault(IssueFoundDto item) => item.TreeId == "default";

    static int QueueAdvance(string queue) => queue switch
    {
        "Done" => 4,
        "Review" => 3,
        "In Progress" => 2,
        "Backlog" => 1,
        _ => 0,
    };

    /// <summary>Предупреждения: счётчик, задачи без коммитов, отставшие деревья и Temp, Serena.</summary>
    public static IReadOnlyList<string> BuildWarnings(IssuesStatusDto issues, WorktreeStatusDto worktrees)
    {
        var warnings = new List<string>();

        if (issues.CounterStale)
        {
            warnings.Add(
                $"счётчик Issues отстал: {issues.Counter} < {issues.MaxIssue} — "
                + "Tools\\issues\\run.cmd counter sync");
        }

        foreach (var group in issues.InProgress.Where(group => group.Commits == 0))
            warnings.Add($"задача {group.Number} в In Progress без коммитов");

        warnings.AddRange(worktrees.Warnings);

        if (!worktrees.SerenaAvailable)
            warnings.Add($"Serena недоступна: {worktrees.SerenaError}");

        return warnings;
    }

    /// <summary>
    /// Запущенные прокси: ни `issues`, ни `worktree` про сам прокси не знают — читаем процессы через WMI.
    /// WMI недоступен — строки о прокси просто не будет, остальной отчёт не страдает.
    /// </summary>
    static IReadOnlyList<ProxyDto> ReadProxies()
    {
        if (!OperatingSystem.IsWindows()) { return []; }

        var proxies = new List<ProxyDto>();
        try
        {
            using var searcher = new ManagementObjectSearcher(
                "SELECT ProcessId, CommandLine, ExecutablePath FROM Win32_Process WHERE Name = 'serena-proxy.exe'");

            foreach (var item in searcher.Get().Cast<ManagementBaseObject>())
            {
                var proxy = ParseProxy(
                    Convert.ToInt32(item["ProcessId"]),
                    item["CommandLine"] as string,
                    item["ExecutablePath"] as string);
                if (proxy is not null) { proxies.Add(proxy); }
            }
        }
        catch (ManagementException)
        {
            // без WMI показывать нечего
        }

        return proxies;
    }

    /// <summary>Разбор командной строки прокси: транспорт (по умолчанию stdio), порт и корень.</summary>
    public static ProxyDto? ParseProxy(int pid, string? commandLine, string? exe)
    {
        if (string.IsNullOrWhiteSpace(commandLine)
            || !commandLine.Contains("serena-proxy", StringComparison.OrdinalIgnoreCase))
            return null;

        return new ProxyDto(
            pid,
            Option(commandLine, "--transport") ?? "stdio",
            int.TryParse(Option(commandLine, "--port"), out var port) ? port : 0,
            Option(commandLine, "--root"),
            exe);
    }

    static string? Option(string commandLine, string name)
    {
        var match = Regex.Match(commandLine, $"{name}\\s+(?:\"([^\"]+)\"|(\\S+))");
        return match.Success ? (match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value) : null;
    }

    static T? Deserialize<T>(string output)
        where T : class
    {
        var json = JsonPayload.Extract(output);
        return json is null ? null : JsonSerializer.Deserialize<T>(json, Options);
    }

    static string ErrorText(ToolResult result)
        => string.IsNullOrWhiteSpace(result.StandardError) ? $"код {result.ExitCode}" : result.StandardError.Trim();
}
