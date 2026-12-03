using Issues.Core.Features.Locate;
using Worktree.Common;
using Worktree.Features.Status;

namespace Worktree.Features.CleanTemp;

/// <summary>Отчёт `clean-temp`: сколько удалено и сколько оставлено.</summary>
public sealed record CleanTempReport(
    string Issue,
    int RemovedFiles,
    long RemovedBytes,
    int KeptFiles,
    int OlderThanDays,
    bool DryRun);

/// <summary>
/// `clean-temp NNN`: удаляет из `Temp` рабочего дерева задачи файлы старше срока.
/// Границы: только каталог `Temp` найденного дерева; основное дерево и чужие деревья не трогаются.
/// </summary>
public static class CleanTempCommand
{
    public static async Task<int> ExecuteAsync(
        string repoRoot,
        string worktreesRoot,
        string baseBranch,
        string number,
        int olderThanDays,
        bool dryRun,
        bool json,
        CancellationToken cancellationToken)
    {
        if (olderThanDays <= 0)
        {
            Console.Error.WriteLine("worktree: --older-than должен быть больше нуля.");
            return 1;
        }

        IssueId issue;
        try
        {
            issue = IssueId.Parse(number);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"worktree: {ex.Message}");
            return 1;
        }

        var scanner = new WorktreeScanner(new GitClient(repoRoot), baseBranch);
        var snapshot = await scanner.ReadAsync(worktreesRoot, includeSerena: false, cancellationToken);
        var treePath = snapshot.Worktrees
            .FirstOrDefault(worktree => worktree.IssueNumber == issue.Number)
            ?.Path;
        if (treePath is null)
        {
            Console.Error.WriteLine($"worktree: дерево задачи {issue.Normalized} не найдено в {snapshot.WorktreesRoot}");
            return 3;
        }

        var temp = Path.Combine(treePath, "Temp");
        if (!Directory.Exists(temp))
        {
            Print(json, new CleanTempReport(issue.Normalized, 0, 0, 0, olderThanDays, dryRun), "Temp пуст");
            return 0;
        }

        var cutoff = DateTime.UtcNow.AddDays(-olderThanDays);
        long removedBytes = 0;
        var removed = 0;
        var kept = 0;

        foreach (var file in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (File.GetLastWriteTimeUtc(file) >= cutoff)
            {
                kept++;
                continue;
            }

            removedBytes += new FileInfo(file).Length;
            removed++;
            if (!dryRun)
                File.Delete(file);
        }

        if (!dryRun)
            RemoveEmptyDirectories(temp);

        var report = new CleanTempReport(issue.Normalized, removed, removedBytes, kept, olderThanDays, dryRun);
        Print(json, report, $"Temp дерева {issue.Normalized}: удалено {removed} файлов, {Megabytes(removedBytes)} "
                            + $"(старше {olderThanDays} дн.); оставлено {kept}"
                            + (dryRun ? " — dry-run, ничего не удалено" : ""));
        return 0;
    }

    static void Print(bool json, CleanTempReport report, string text)
    {
        if (json)
            Console.WriteLine(JsonOutput.Serialize(report));
        else
            Console.WriteLine(text);
    }

    /// <summary>Удаляет пустые каталоги снизу вверх, корень Temp оставляет.</summary>
    static void RemoveEmptyDirectories(string root)
    {
        foreach (var directory in Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                     .OrderByDescending(path => path.Length))
        {
            if (Directory.Exists(directory)
                && !Directory.EnumerateFileSystemEntries(directory).Any())
            {
                Directory.Delete(directory);
            }
        }
    }

    static string Megabytes(long bytes) => $"{bytes / (1024.0 * 1024.0):0.#} МБ";
}
