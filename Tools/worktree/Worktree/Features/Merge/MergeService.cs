using Issues.Core.Features.Locate;
using Worktree.Common;
using Worktree.Features.Status;

namespace Worktree.Features.Merge;

/// <summary>Влить ветку в базу нельзя: код возврата и причина.</summary>
public sealed class MergeException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}

public sealed record MergeResult(
    string Branch,
    string BaseBranch,
    string TaskPath,
    int Ahead,
    int Behind,
    bool AlreadyMerged,
    bool DryRun,
    string MergeCommit);

/// <summary>
/// `merge`: вливает ветку задачи в базу из основного дерева, всегда `--no-ff` (на `dev` остаётся
/// явный коммит вливания). Проверки — до merge: основное дерево на базе и чистое, дерево задачи
/// чистое, ветка не отстала. Конфликт не разрешаем за автора: оставляем merge как есть.
/// </summary>
public sealed class MergeService(GitClient git, string baseBranch)
{
    public async Task<MergeResult> MergeAsync(
        string number,
        bool allowBehind,
        bool showAllowBehindHint,
        bool dryRun,
        CancellationToken cancellationToken)
    {
        IssueId id;
        try
        {
            id = IssueId.Parse(number);
        }
        catch (ArgumentException ex)
        {
            throw new MergeException(1, ex.Message);
        }

        var entries = WorktreeListParser.Parse(
            await git.RunAsync(cancellationToken, "worktree", "list", "--porcelain"));
        if (entries.Count == 0)
        {
            throw new MergeException(4, "git worktree list не вернул ни одного дерева");
        }

        var defaultPath = Path.GetFullPath(entries[0].Path);
        var task = FindTask(entries, id.Number);
        if (task is null)
        {
            throw new MergeException(3, $"рабочее дерево задачи {id.Number} не найдено");
        }

        if (task.Branch is null || task.Detached)
        {
            throw new MergeException(2, $"дерево {task.Path} без ветки — вливать нечего");
        }

        var branch = task.Branch;
        var taskPath = Path.GetFullPath(task.Path);
        if (TaskBranchIdentity.Find(id.Number, branch, taskPath) is { } mismatch)
        {
            throw new MergeException(
                2,
                $"дерево задачи {id.Number} ({mismatch.Path}) держит ветку {mismatch.Branch} задачи {mismatch.Actual}: "
                + $"merge вливает только выгруженную ветку. Переключите дерево на ветку задачи {id.Number} "
                + $"или выполните worktree merge {mismatch.Actual}");
        }

        var defaultGit = new GitClient(defaultPath);

        var currentBase = (await defaultGit.RunAsync(cancellationToken, "branch", "--show-current")).Trim();
        if (!currentBase.Equals(baseBranch, StringComparison.Ordinal))
        {
            throw new MergeException(
                2,
                $"основное дерево на «{currentBase}», а не на «{baseBranch}» — переключите его");
        }

        var defaultChanges = GitFacts.Lines(await defaultGit.RunAsync(
            cancellationToken, "status", "--porcelain", "--untracked-files=normal"));
        if (defaultChanges.Count > 0)
        {
            throw new MergeException(
                2,
                "в основном дереве есть незакоммиченные изменения: "
                + string.Join("; ", defaultChanges.Take(10)));
        }

        var mergeInProgress = (await defaultGit.TryRunAsync(
            cancellationToken, "rev-parse", "-q", "--verify", "MERGE_HEAD")).ExitCode == 0;
        if (mergeInProgress)
        {
            throw new MergeException(2, "в основном дереве незавершённый merge — завершите его или отмените");
        }

        var taskGit = new GitClient(taskPath);
        var taskChanges = GitFacts.Lines(await taskGit.RunAsync(
            cancellationToken, "status", "--porcelain", "--untracked-files=normal"));
        if (taskChanges.Count > 0)
        {
            throw new MergeException(
                2,
                "в дереве задачи есть незакоммиченные изменения: "
                + string.Join("; ", taskChanges.Take(10)));
        }

        var ahead = await GitFacts.CountAsync(defaultGit, $"{baseBranch}..{branch}", cancellationToken);
        var behind = await GitFacts.CountAsync(defaultGit, $"{branch}..{baseBranch}", cancellationToken);

        if (ahead == 0)
        {
            return new MergeResult(branch, baseBranch, taskPath, 0, behind, true, dryRun, "");
        }

        if (behind > 0 && !allowBehind)
        {
            var hint = showAllowBehindHint ? " или повторите с --allow-behind" : "";
            throw new MergeException(
                2,
                $"ветка отстала от {baseBranch} на {behind} — выполните worktree sync {id.Number}{hint}");
        }

        if (dryRun)
        {
            return new MergeResult(branch, baseBranch, taskPath, ahead, behind, false, true, "");
        }

        // Directory rename detection принимает опустевшую очередь (Review → Done) за переименование
        // каталога и утаскивает файл задачи в чужую очередь; очереди — независимые каталоги.
        var merge = await defaultGit.TryRunAsync(
            cancellationToken, "-c", "merge.directoryRenames=false", "merge", "--no-ff", "--no-edit", branch);
        if (merge.ExitCode != 0)
        {
            var conflicts = GitFacts.Lines(await defaultGit.RunAsync(
                cancellationToken, "diff", "--name-only", "--diff-filter=U"));

            var detail = conflicts.Count > 0
                ? "конфликт merge: " + string.Join("; ", conflicts)
                : $"git merge завершился с кодом {merge.ExitCode}: {merge.StdErr.Trim()}";

            throw new MergeException(
                2,
                detail + ". Разрешите конфликт и закоммитьте либо отмените merge в основном дереве");
        }

        var ancestor = await defaultGit.TryRunAsync(
            cancellationToken, "merge-base", "--is-ancestor", branch, baseBranch);
        if (ancestor.ExitCode != 0)
        {
            throw new MergeException(4, "после merge ветка не предок базы — проверьте историю");
        }

        var commit = (await defaultGit.RunAsync(cancellationToken, "rev-parse", "HEAD")).Trim();
        return new MergeResult(branch, baseBranch, taskPath, ahead, behind, false, false, commit);
    }

    private static GitWorktreeEntry? FindTask(IReadOnlyList<GitWorktreeEntry> entries, int taskNumber)
    {
        for (var index = 1; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (GitFacts.IssueNumber(entry.Branch) == taskNumber)
            {
                return entry;
            }

            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(entry.Path));
            if (name.Equals(taskNumber.ToString(), StringComparison.Ordinal)
                || name.StartsWith(taskNumber + "-", StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }
}
