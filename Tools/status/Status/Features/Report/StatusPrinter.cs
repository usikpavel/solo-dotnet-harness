using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using Tools.Common.Text;

namespace Status.Features.Report;

/// <summary>
/// Текст сводного отчёта человеку. Отчёт собирается целиком и печатается одной записью: харнесс
/// теряет хвост, когда инструмент пишет много мелких строк и сразу завершается (задача 235).
/// </summary>
public static class StatusPrinter
{
    public static string Render(StatusReport report)
    {
        var issues = report.Issues;
        var worktrees = report.Worktrees;

        var lines = new List<string>
        {
            $"status (repo: {report.RepoRoot}, base: {report.BaseBranch})",
            $"branch: {report.CurrentBranch}",
            $"issues: In Progress {issues.InProgress.Count} task(s) / {issues.InProgress.Sum(group => group.Files.Count)} file(s), "
            + $"Review {issues.Review.Count} task(s) / {issues.Review.Sum(group => group.Files.Count)} file(s), "
            + $"counter {issues.Counter} ({(issues.CounterStale ? "stale" : "ok")})",
        };

        lines.AddRange(issues.InProgress.Select(group =>
            $"  [In Progress] {group.Number}  commits={group.Commits}  last={group.Last}  "
            + $"branch={(group.HasBranch ? "yes" : "no")} merged={(group.Merged ? "yes" : "no")}"));

        lines.AddRange(issues.Review.Select(group =>
            $"  [Review] {group.Number}  commits={group.Commits}  last={group.Last}"));

        var trees = worktrees.Worktrees.Where(tree => !tree.IsDefault).ToList();
        lines.Add($"worktrees: total {trees.Count}");
        foreach (var tree in trees)
        {
            lines.Add(
                $"  [{tree.State}] {tree.Branch}  ahead {tree.Ahead}  behind {tree.Behind}  "
                + $"changes {tree.Changes}  temp {Bytes(tree.TempBytes)}");
            lines.Add($"    path: {tree.Path}");
        }

        var proxies = report.Proxies;
        lines.Add(proxies.Count == 0 ? "proxy: not running" : $"proxy: {proxies.Count}");
        foreach (var proxy in proxies)
        {
            lines.Add(
                $"  pid={proxy.Pid}  transport={proxy.Transport}  port={proxy.Port}  "
                + $"root={proxy.Root ?? "(default)"}");
            if (proxy.Exe is not null)
                lines.Add($"    exe: {proxy.Exe}");
        }

        lines.Add(worktrees.SerenaAvailable
            ? $"serena: {worktrees.SerenaInstances.Count} instance(s), orphan {worktrees.OrphanSerena.Count}"
            : $"serena: unavailable — {worktrees.SerenaError}");

        if (report.Warnings.Count == 0)
        {
            lines.Add("warnings: none");
            return ConsoleOutput.Lines(lines);
        }

        lines.Add($"warnings: {report.Warnings.Count}");
        lines.AddRange(report.Warnings.Select(warning => $"  warning: {warning}"));
        return ConsoleOutput.Lines(lines);
    }

    /// <summary>Сводка по одной задаче: где лежит, в каком дереве и что делать дальше.</summary>
    public static string RenderTask(TaskStatusDto task)
    {
        var lines = new List<string>
        {
            $"task: {task.Number}",
            $"queue: {task.Queue}",
            $"path: {task.Path}",
        };

        if (task.Copies.Count > 1)
        {
            lines.Add($"copies: {task.Copies.Count}");
            lines.AddRange(task.Copies.Select(copy =>
                $"  [{copy.Queue}] {copy.Path}"
                + (copy.TreeId == "default" ? "  (основное дерево)" : $"  (дерево {copy.TreeId})")));
            if (task.Copies.All(copy => copy.TreeId != "default"))
                lines.Add("warning: копии в основном дереве нет — показана лучшая по очереди");
            else if (task.Copies[0].TreeId != "default")
                lines.Add($"warning: копия основного дерева отстаёт — показана копия из дерева {task.Copies[0].TreeId}");
        }

        lines.Add($"tree: {task.Tree ?? "(нет)"}");
        lines.Add($"branch: {task.Branch ?? "(нет)"}");
        lines.Add($"ahead: {task.Ahead?.ToString(CultureInfo.InvariantCulture) ?? "-"}  "
            + $"behind: {task.Behind?.ToString(CultureInfo.InvariantCulture) ?? "-"}");
        lines.Add($"merged: {(task.Merged ? "yes" : "no")}  ready: {(task.Ready ? "yes" : "no")}");
        lines.Add($"next: {task.Next}");

        return ConsoleOutput.Lines(lines);
    }

    static string Bytes(long bytes) => bytes switch
    {
        >= 1024 * 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / (1024.0 * 1024.0):0.#} MB"),
        >= 1024 => string.Create(CultureInfo.InvariantCulture, $"{bytes / 1024.0:0.#} KB"),
        _ => string.Create(CultureInfo.InvariantCulture, $"{bytes} B"),
    };
}

/// <summary>Машинный формат сводного отчёта.</summary>
public static class ReportJson
{
    static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static string Serialize(StatusReport report) => JsonSerializer.Serialize(report, Options);

    public static string SerializeTask(TaskStatusDto task) => JsonSerializer.Serialize(task, Options);
}
