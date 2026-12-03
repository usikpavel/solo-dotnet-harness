using Worktree.Common;

namespace Worktree.Features.Status;

/// <summary>
/// Предупреждения `status`: дерево задачи держит ветку другой задачи и ветки `issue/*`, не влитые в базу
/// и не выгруженные ни в одном дереве. Первое означает, что `merge`/`close`/`sync` с номером откажут;
/// второе — работу, которая после `close` осталась только в refs и в отчёте деревьев не видна.
/// </summary>
public static class WorktreeWarnings
{
    const long TempWarningBytes = 100L * 1024 * 1024;
    public static async Task<IReadOnlyList<string>> CollectAsync(
        GitClient git,
        string baseBranch,
        IReadOnlyList<WorktreeEntry> worktrees,
        CancellationToken cancellationToken)
    {
        var warnings = new List<string>();

        foreach (var worktree in worktrees)
        {
            if (worktree.IsDefault || worktree.Detached || worktree.Branch is null)
            {
                continue;
            }

            var directoryNumber = TaskBranchIdentity.DirectoryNumber(worktree.Path);
            var branchNumber = GitFacts.IssueNumber(worktree.Branch);
            if (directoryNumber is null || branchNumber is null || directoryNumber == branchNumber)
            {
                continue;
            }

            warnings.Add(
                $"дерево задачи {directoryNumber} ({worktree.Path}) держит ветку {worktree.Branch} "
                + $"задачи {branchNumber}: merge/close/sync с номером {directoryNumber} откажут");
        }

        foreach (var worktree in worktrees.Where(entry => !entry.IsDefault))
        {
            if (worktree.IssueNumber is not { } number)
            {
                continue;
            }

            if (worktree.Behind is > 0)
            {
                warnings.Add(
                    $"дерево задачи {number} отстало от {baseBranch} на {worktree.Behind} коммит(ов) — "
                    + $"влейте свежий: Tools\\worktree\\run.cmd sync {number}");
            }

            if (worktree.TempBytes > TempWarningBytes)
            {
                warnings.Add(
                    $"Temp дерева {number} — {worktree.TempBytes / (1024 * 1024)} МБ: уберите за собой — "
                    + $"Tools\\worktree\\run.cmd clean-temp {number}");
            }
        }

        var checkedOut = worktrees
            .Where(worktree => worktree.Branch is not null)
            .Select(worktree => worktree.Branch!)
            .ToHashSet(StringComparer.Ordinal);

        var unmerged = GitFacts.Lines(await git.RunAsync(
            cancellationToken,
            "branch",
            "--list",
            "issue/*",
            "--no-merged",
            baseBranch,
            "--format=%(refname:short)"));

        foreach (var branch in unmerged)
        {
            if (checkedOut.Contains(branch))
            {
                continue;
            }

            warnings.Add(
                $"ветка {branch} не влита в {baseBranch} и не выгружена ни в одном дереве — "
                + "работа вне базы: возьмите её worktree start <номер> или влейте вручную");
        }

        return warnings;
    }
}
