using System.Globalization;
using System.Text.RegularExpressions;
using Worktree.Common;

namespace Worktree.Features.Status;

/// <summary>Снимок всех рабочих деревьев и (по запросу) инстансов Serena.</summary>
public sealed record WorktreeSnapshot(
    string RepoRoot,
    string BaseBranch,
    string WorktreesRoot,
    string DefaultPath,
    IReadOnlyList<WorktreeEntry> Worktrees,
    IReadOnlyList<SerenaInstance> SerenaInstances,
    bool SerenaAvailable,
    string? SerenaError);

/// <summary>
/// Читает `git worktree list --porcelain` и по каждому дереву — свои коммиты, отставание от базы,
/// грязь, последний коммит, `Temp/` и инстанс Serena. Ничего не меняет.
/// </summary>
public sealed class WorktreeScanner(GitClient git, string baseBranch)
{
    private static readonly Regex IssueInBranch = new(@"^issue/(\d+)(?:-|$)", RegexOptions.Compiled);

    public string BaseBranch { get; } = baseBranch;

    public async Task<WorktreeSnapshot> ReadAsync(
        string? worktreesRoot,
        bool includeSerena,
        CancellationToken cancellationToken)
    {
        var porcelain = await git.RunAsync(cancellationToken, "worktree", "list", "--porcelain");
        var entries = WorktreeListParser.Parse(porcelain);
        if (entries.Count == 0)
        {
            throw new InvalidOperationException("git worktree list не вернул ни одного дерева");
        }

        var defaultPath = Path.GetFullPath(entries[0].Path);
        var root = string.IsNullOrWhiteSpace(worktreesRoot)
            ? WorktreeSettings.DefaultWorktreesRoot(defaultPath)
            : Path.GetFullPath(worktreesRoot);

        var serena = includeSerena
            ? await new SerenaClient(Path.Combine(git.WorkingDirectory, "Tools", "serena-proxy", "run.cmd"))
                .ReadAsync(cancellationToken)
            : new SerenaStatus(true, [], null);

        var worktrees = new List<WorktreeEntry>(entries.Count);
        for (var index = 0; index < entries.Count; index++)
        {
            worktrees.Add(await ReadEntryAsync(
                entries[index],
                isDefault: index == 0,
                root,
                serena.Instances,
                cancellationToken));
        }

        return new WorktreeSnapshot(
            git.WorkingDirectory,
            BaseBranch,
            root,
            defaultPath,
            worktrees,
            serena.Instances,
            serena.Available,
            serena.Error);
    }

    private async Task<WorktreeEntry> ReadEntryAsync(
        GitWorktreeEntry entry,
        bool isDefault,
        string worktreesRoot,
        IReadOnlyList<SerenaInstance> instances,
        CancellationToken cancellationToken)
    {
        var path = Path.GetFullPath(entry.Path);
        // `prunable` от git — та же мёртвая запись: каталог мог остаться, а gitdir уже нет.
        var missing = !Directory.Exists(path) || entry.PrunableReason is not null;
        var isForeign = !isDefault && !IsUnderRoot(path, worktreesRoot);
        var locked = entry.LockedReason is not null;

        int? ahead = null;
        int? behind = null;
        var changes = new List<string>();
        string? lastDate = null;
        string? lastSubject = null;
        long tempFiles = 0;
        long tempBytes = 0;

        if (!missing)
        {
            var worktreeGit = new GitClient(path);

            if (!isDefault && entry.Branch is not null && !entry.Detached)
            {
                ahead = await CountAsync(worktreeGit, $"{BaseBranch}..HEAD", cancellationToken);
                behind = await CountAsync(worktreeGit, $"HEAD..{BaseBranch}", cancellationToken);
            }

            changes.AddRange(Lines(await worktreeGit.RunAsync(
                cancellationToken, "status", "--porcelain", "--untracked-files=normal")));

            var lastCommit = (await worktreeGit.RunAsync(
                cancellationToken, "log", "-1", "--date=short", "--pretty=format:%ad%x09%s")).Split('\t', 2);
            if (lastCommit.Length == 2)
            {
                lastDate = lastCommit[0];
                lastSubject = lastCommit[1];
            }

            (tempFiles, tempBytes) = await CountTempAsync(worktreeGit, path, cancellationToken);
        }

        return new WorktreeEntry(
            path,
            entry.Branch,
            entry.Head,
            isDefault,
            isForeign,
            entry.Detached,
            locked,
            missing,
            ahead,
            behind,
            changes.Count,
            changes.Take(10).ToList(),
            lastDate,
            lastSubject,
            IssueNumber(entry.Branch),
            tempFiles,
            tempBytes,
            instances.FirstOrDefault(instance => SamePath(instance.Root, path)),
            WorktreeStateClassifier.Classify(
                isDefault, isForeign, missing, entry.Detached, locked, ahead, changes.Count));
    }

    private static async Task<int> CountAsync(GitClient client, string range, CancellationToken cancellationToken)
    {
        var text = (await client.RunAsync(cancellationToken, "rev-list", "--count", range)).Trim();
        return int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : 0;
    }

    private static IEnumerable<string> Lines(string text)
        => text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => line.Length > 0);

    private static int? IssueNumber(string? branch)
    {
        var match = IssueInBranch.Match(branch ?? "");
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    private static bool IsUnderRoot(string path, string root)
    {
        var fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var fullRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        return fullPath.Equals(fullRoot, StringComparison.OrdinalIgnoreCase)
               || fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool SamePath(string left, string right)
        => Path.TrimEndingDirectorySeparator(Path.GetFullPath(left))
            .Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)), StringComparison.OrdinalIgnoreCase);

    private static async Task<(long Files, long Bytes)> CountTempAsync(
        GitClient client,
        string worktreePath,
        CancellationToken cancellationToken)
    {
        // Только игнорируемые файлы: `Temp/.gitignore` под git, и потерять его нельзя.
        var listing = await client.RunAsync(
            cancellationToken, "ls-files", "--others", "--ignored", "--exclude-standard", "--", "Temp");

        long files = 0;
        long bytes = 0;
        foreach (var relative in Lines(listing))
        {
            var full = Path.Combine(worktreePath, relative.Replace('/', Path.DirectorySeparatorChar));
            try
            {
                files++;
                bytes += new FileInfo(full).Length;
            }
            catch (IOException)
            {
                // Файл исчез или занят — для сводки это не важно.
            }
        }

        return (files, bytes);
    }
}
