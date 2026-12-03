using System.Globalization;
using Issues.Core.Features.Locate;
using Worktree.Common;
using Worktree.Features.Status;

namespace Worktree.Features.Close;

/// <summary>Снять дерево нельзя: код возврата и причина.</summary>
public sealed class CloseException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}

public sealed record CloseResult(
    string Path,
    string Branch,
    bool DryRun,
    bool Merged,
    bool Forced,
    bool SerenaStopped,
    bool BranchDeleted,
    IReadOnlyList<string> DiscardedTemp,
    IReadOnlyList<string> Actions,
    IReadOnlyList<string> Warnings);

/// <summary>
/// `close`: гасит Serena корня (до снятия каталога — по пути живого корня), снимает дерево, удаляет
/// влитую ветку. Не влитую ветку и грязь не снимает без `--force`; `Temp/` не переносит — показывает
/// файлы и требует явного `--discard-temp` (Temp — временные файлы, а писать в Temp основного дерева
/// запрещено правилом работы только в своём worktree).
/// </summary>
public sealed class CloseService(GitClient git, string baseBranch)
{
    public async Task<CloseResult> CloseAsync(
        string number,
        bool force,
        bool discardTemp,
        bool keepBranch,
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
            throw new CloseException(1, ex.Message);
        }

        var entries = WorktreeListParser.Parse(
            await git.RunAsync(cancellationToken, "worktree", "list", "--porcelain"));
        if (entries.Count == 0)
        {
            throw new CloseException(4, "git worktree list не вернул ни одного дерева");
        }

        var defaultPath = Path.GetFullPath(entries[0].Path);
        var task = WorktreeLookup.FindTask(entries, id.Number);
        if (task is null)
        {
            throw new CloseException(3, $"рабочее дерево задачи {id.Number} не найдено");
        }

        if (task.Branch is null || task.Detached)
        {
            throw new CloseException(2, $"дерево {task.Path} без ветки — снимите его вручную");
        }

        var path = Path.GetFullPath(task.Path);
        var branch = task.Branch;
        if (TaskBranchIdentity.Find(id.Number, branch, path) is { } mismatch)
        {
            throw new CloseException(
                2,
                $"дерево задачи {id.Number} ({mismatch.Path}) держит ветку {mismatch.Branch} задачи {mismatch.Actual}: "
                + $"close снял бы дерево и удалил только эту ветку. Переключите дерево на ветку задачи {id.Number}, "
                + $"а дерево задачи {mismatch.Actual} закрывайте отдельно");
        }

        var worktreeGit = new GitClient(path);

        var merged = (await worktreeGit.TryRunAsync(
            cancellationToken, "merge-base", "--is-ancestor", branch, baseBranch)).ExitCode == 0;

        if (!merged && !force)
        {
            var lost = GitFacts.Lines(await worktreeGit.RunAsync(
                cancellationToken, "log", "--oneline", $"{baseBranch}..{branch}"));

            throw new CloseException(
                2,
                $"ветка не влита в {baseBranch}: {string.Join("; ", lost.Take(10))}. "
                + "Осознанно — повторите с --force");
        }

        var changes = GitFacts.Lines(await worktreeGit.RunAsync(
            cancellationToken, "status", "--porcelain", "--untracked-files=normal"));
        if (changes.Count > 0 && !force)
        {
            throw new CloseException(
                2,
                "в дереве есть незакоммиченные изменения: "
                + string.Join("; ", changes.Take(10))
                + ". Осознанно — повторите с --force");
        }

        var temp = GitFacts.Lines(await worktreeGit.RunAsync(
            cancellationToken, "ls-files", "--others", "--ignored", "--exclude-standard", "--", "Temp"));
        if (temp.Count > 0 && !discardTemp)
        {
            throw new CloseException(
                2,
                $"в Temp/ есть файлы: {string.Join("; ", temp.Take(10))}"
                + (temp.Count > 10 ? $"; и ещё {temp.Count - 10}" : "")
                + ". Сохраните нужное или повторите с --discard-temp");
        }

        var ignored = GitFacts.Lines(await worktreeGit.RunAsync(
                cancellationToken, "status", "--porcelain", "--ignored=matching", "--untracked-files=normal"))
            .Count(line => line.StartsWith("!!", StringComparison.Ordinal));

        var actions = new List<string>
        {
            $"stop Serena for {path}",
            "git worktree remove" + (force ? " --force" : "") + $" {path}",
        };
        if (!keepBranch)
        {
            actions.Add($"git branch {(merged ? "-d" : "-D")} {branch}");
        }

        actions.Add("git worktree prune");

        var warnings = new List<string>();
        if (ignored > 0)
        {
            warnings.Add($"игнорируемых артефактов: {ignored} (bin/obj и подобные — снятию не мешают)");
        }

        if (dryRun)
        {
            return new CloseResult(
                path, branch, true, merged, force, false, false,
                discardTemp ? temp : [], actions, warnings);
        }

        var (stopped, serenaWarning, serenaError) = await StopSerenaAsync(path, cancellationToken);
        if (serenaError is not null)
        {
            throw new CloseException(6, serenaError);
        }

        if (serenaWarning is not null)
        {
            warnings.Add(serenaWarning);
        }

        try
        {
            if (force)
            {
                await git.RunAsync(cancellationToken, "worktree", "remove", "--force", path);
            }
            else
            {
                await git.RunAsync(cancellationToken, "worktree", "remove", path);
            }
        }
        catch (GitException ex)
        {
            throw new CloseException(
                4,
                $"не удалось снять дерево: {ex.Message}. "
                + "Закройте Visual Studio и терминалы в этом каталоге и повторите");
        }

        await git.RunAsync(cancellationToken, "worktree", "prune", "--verbose");

        var branchDeleted = false;
        if (!keepBranch)
        {
            await git.RunAsync(cancellationToken, "branch", merged ? "-d" : "-D", branch);
            branchDeleted = true;
        }

        try
        {
            var taskId = new IssueId(id.Number, [id.Number]);
            var issue = IssueLocator.Find(defaultPath, taskId)
                .FirstOrDefault(item => item.Id == id.Number.ToString(CultureInfo.InvariantCulture));

            if (issue is { Queue: "In Progress" })
            {
                warnings.Add($"файл задачи {id.Number} всё ещё в In Progress — работа влита не по правилам");
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            // Файл задачи — подсказка, а не предусловие: закрытие не блокируем.
        }

        return new CloseResult(
            path, branch, false, merged, force, stopped, branchDeleted,
            discardTemp ? temp : [], actions, warnings);
    }

    private async Task<(bool Stopped, string? Warning, string? Error)> StopSerenaAsync(
        string worktreePath,
        CancellationToken cancellationToken)
    {
        var client = new SerenaClient(Path.Combine(
            git.WorkingDirectory, "Tools", "serena-proxy", "run.cmd"));

        var stop = await client.RunAsync(["stop", worktreePath], cancellationToken);
        if (!stop.Available)
        {
            return (false, $"инстанс Serena не проверен: {stop.Error}", null);
        }

        if (stop.ExitCode != 0)
        {
            return (false, null,
                $"serena-proxy stop завершился с кодом {stop.ExitCode}: {stop.StdErr.Trim()}");
        }

        var status = await client.ReadAsync(cancellationToken);
        if (!status.Available)
        {
            return (true, $"Serena остановлена, проверить не удалось: {status.Error}", null);
        }

        if (status.Instances.Any(instance => GitFacts.SamePath(instance.Root, worktreePath)))
        {
            return (false, null, $"инстанс Serena для {worktreePath} всё ещё жив — закройте его и повторите");
        }

        return (true, null, null);
    }
}
