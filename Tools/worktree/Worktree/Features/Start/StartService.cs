using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Issues.Core.Features.Locate;
using Tools.Common.Text;
using Worktree.Common;
using Worktree.Features.Status;

namespace Worktree.Features.Start;

/// <summary>Начать работу нельзя: код возврата и понятная причина.</summary>
public sealed class StartException(int code, string message) : Exception(message)
{
    public int Code { get; } = code;
}

public sealed record StartResult(
    int Id,
    string Path,
    string Branch,
    string Root,
    bool Created,
    bool Reused,
    string IssueFile,
    bool SlugAuto,
    BuildReport Build,
    int? Behind);

/// <summary>
/// `start`: рабочее место задачи за один шаг — ветка от базы, дерево в общем корне, файл задачи
/// в `In Progress` с коммитом, сборка. Повторный запуск переиспользует дерево и только доводит
/// файл задачи до нужного состояния.
/// </summary>
public sealed class StartService(GitClient git, string baseBranch)
{
    private static readonly HashSet<string> AllowedQueues = new(StringComparer.OrdinalIgnoreCase)
    {
        "Backlog", "Immediately", "Delayed", "In Progress",
    };

    private static readonly Regex IssueInBranch = new(@"^issue/(\d+)(?:-|$)", RegexOptions.Compiled);

    /// <summary>Попытки коммита при занятом `index.lock`: чужой `git status` держит lock миллисекунды.</summary>
    const int CommitAttempts = 10;

    /// <summary>Пауза между попытками коммита.</summary>
    static readonly TimeSpan CommitRetryDelay = TimeSpan.FromMilliseconds(100);

    public async Task<StartResult> StartAsync(
        string number,
        string? slugOverride,
        string? branchOverride,
        string? worktreesRoot,
        bool noBuild,
        CancellationToken cancellationToken)
    {
        IssueId id;
        try
        {
            id = IssueId.Parse(number);
        }
        catch (ArgumentException ex)
        {
            throw new StartException(1, ex.Message);
        }

        var porcelain = await git.RunAsync(cancellationToken, "worktree", "list", "--porcelain");
        var entries = WorktreeListParser.Parse(porcelain);
        if (entries.Count == 0)
        {
            throw new StartException(4, "git worktree list не вернул ни одного дерева");
        }

        var defaultPath = Path.GetFullPath(entries[0].Path);
        var worktreesDirectory = string.IsNullOrWhiteSpace(worktreesRoot)
            ? WorktreeSettings.DefaultWorktreesRoot(defaultPath)
            : Path.GetFullPath(worktreesRoot);
        Directory.CreateDirectory(worktreesDirectory);

        var taskNumber = id.Parts[0];
        var existing = FindExisting(entries, taskNumber, branchOverride);
        if (id.Parts.Count > 1 && existing is null)
        {
            throw new StartException(
                2,
                $"сначала создайте дерево задачи {taskNumber}: worktree start {taskNumber}");
        }

        var issueRoot = existing is null ? defaultPath : Path.GetFullPath(existing.Path);
        var issue = TryFindIssue(issueRoot, id);
        if (issue is null && existing is not null && TryFindIssue(defaultPath, id) is not null)
        {
            // Дерево могло отстать от базы: файл задачи есть в основном дереве, но не в дереве задачи.
            // Без этой ветки `start` отвечал «задача не найдена» и уводил в пересборку инструмента (190.1).
            throw new StartException(
                2,
                $"дерево {existing.Path} отстало от {baseBranch}: файла задачи в нём нет; "
                + $"влейте свежий — Tools\\worktree\\run.cmd sync {id.Normalized}");
        }

        if (issue is null)
            throw new StartException(3, $"задача {id.Normalized} не найдена");

        // Проверка до создания дерева: иначе неудачный `start` оставляет ветку и дерево на старом
        // состоянии базы, а повторный запуск переиспользует их (190.1).
        if (existing is null)
            await EnsureIssueInBaseAsync(issue.RelativePath, cancellationToken);

        string path;
        string branch;
        var created = false;

        if (existing is not null)
        {
            path = Path.GetFullPath(existing.Path);
            branch = existing.Branch
                ?? throw new StartException(2, $"дерево {path} без ветки — снимите его и создайте заново");
        }
        else
        {
            var slug = slugOverride is { Length: > 0 } ? slugOverride : TitleSlug.FromIssue(issue);
            branch = branchOverride is { Length: > 0 } ? branchOverride : $"issue/{taskNumber}-{slug}";
            path = Path.Combine(worktreesDirectory, $"{taskNumber}-{slug}");
            if (Directory.Exists(path))
            {
                throw new StartException(
                    2,
                    $"каталог {path} уже существует, но не зарегистрирован как worktree");
            }

            var branchExists = (await git.RunAsync(cancellationToken, "branch", "--list", branch))
                .Trim().Length > 0;

            if (branchExists)
            {
                await git.RunAsync(cancellationToken, "worktree", "add", path, branch);
            }
            else
            {
                await git.RunAsync(cancellationToken, "worktree", "add", "-b", branch, path, baseBranch);
            }

            created = true;
        }

        var behind = existing is null ? null : await CountBehindAsync(path, cancellationToken);
        var issueFile = await MoveIssueAsync(path, issue, id, cancellationToken);

        var build = noBuild
            ? new BuildReport(BuildStatus.Skipped, -1, [])
            : await new TreeBuilder().BuildAsync(path, cancellationToken);

        var slugAuto = created && slugOverride is not { Length: > 0 };
        return new StartResult(taskNumber, path, branch, path, created, !created, issueFile, slugAuto, build, behind);
    }

    private static GitWorktreeEntry? FindExisting(
        IReadOnlyList<GitWorktreeEntry> entries,
        int taskNumber,
        string? branchOverride)
    {
        foreach (var entry in entries.Skip(1))
        {
            if (branchOverride is { Length: > 0 }
                && string.Equals(entry.Branch, branchOverride, StringComparison.Ordinal))
            {
                return entry;
            }

            if (entry.Branch is not null)
            {
                var match = IssueInBranch.Match(entry.Branch);
                if (match.Success
                    && int.TryParse(match.Groups[1].Value, out var number)
                    && number == taskNumber)
                {
                    return entry;
                }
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

    private static LocatedIssue? TryFindIssue(string repoRoot, IssueId id)
    {
        IReadOnlyList<LocatedIssue> found;
        try
        {
            found = IssueLocator.Find(repoRoot, id);
        }
        catch (InvalidOperationException ex)
        {
            throw new StartException(1, ex.Message);
        }

        if (found.Count == 0)
            return null;

        if (found.Count > 1)
        {
            throw new StartException(
                2,
                $"номер {id.Normalized} найден в нескольких очередях: "
                + string.Join(", ", found.Select(item => item.RelativePath)));
        }

        var issue = found[0];
        if (!AllowedQueues.Contains(issue.Queue))
        {
            throw new StartException(
                2,
                $"задача {id.Normalized} в очереди «{issue.Queue}» — начинать работу нельзя");
        }

        return issue;
    }

    /// <summary>
    /// Файл задачи должен быть в базовой ветке **до** создания дерева: иначе `worktree add` проходит,
    /// перенос файла падает, и остаётся дерево на старом состоянии базы (задача `190.1`).
    /// </summary>
    async Task EnsureIssueInBaseAsync(string relativePath, CancellationToken cancellationToken)
    {
        var result = await git.TryRunAsync(cancellationToken, "cat-file", "-e", $"{baseBranch}:{relativePath}");
        if (result.ExitCode != 0)
            throw new StartException(2, $"файл задачи не закоммичен в ветку {baseBranch}: {relativePath}");
    }

    /// <summary>Насколько дерево отстало от базы (`HEAD..base`) — для подсказки `sync` в выводе `start`.</summary>
    async Task<int?> CountBehindAsync(string worktreePath, CancellationToken cancellationToken)
    {
        var count = (await new GitClient(worktreePath).RunAsync(
            cancellationToken, "rev-list", "--count", $"HEAD..{baseBranch}")).Trim();
        return int.TryParse(count, NumberStyles.None, CultureInfo.InvariantCulture, out var behind) ? behind : null;
    }

    private async Task<string> MoveIssueAsync(
        string worktreePath,
        LocatedIssue issue,
        IssueId id,
        CancellationToken cancellationToken)
    {
        // Issues/<очередь>/<хвост> -> Issues/In Progress/<хвост>
        var parts = issue.RelativePath.Split('/');
        if (parts.Length < 3 || !parts[0].Equals("Issues", StringComparison.Ordinal))
        {
            throw new StartException(2, $"непонятный путь файла задачи: {issue.RelativePath}");
        }

        var rest = string.Join('/', parts.Skip(2));
        var targetRelative = $"Issues/In Progress/{rest}";
        var sourceFull = Path.Combine(worktreePath, issue.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        var targetFull = Path.Combine(worktreePath, targetRelative.Replace('/', Path.DirectorySeparatorChar));

        if (issue.Queue.Equals("In Progress", StringComparison.OrdinalIgnoreCase))
        {
            // Повторный `start` после падения на `index.lock`: файл уже в `In Progress`, а перенос
            // мог остаться в индексе — доводим его до коммита (класс обещает это повторным запуском).
            await CommitStagedMoveAsync(
                new GitClient(worktreePath), worktreePath, targetRelative, CommitMessage(id), cancellationToken);
            return targetRelative;
        }

        if (!File.Exists(sourceFull))
        {
            if (File.Exists(targetFull))
            {
                await CommitStagedMoveAsync(
                    new GitClient(worktreePath), worktreePath, targetRelative, CommitMessage(id), cancellationToken);
                return targetRelative;
            }

            throw new StartException(
                2,
                $"файл задачи не закоммичен в ветку {baseBranch}: {issue.RelativePath}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(targetFull)!);

        string sourceText;
        bool hasBom;
        try
        {
            (sourceText, hasBom) = Utf8TextFile.Read(sourceFull);
        }
        catch (TextEncodingException ex)
        {
            throw new StartException(2, ex.Message);
        }

        var rewritten = RelativeLinks.Rewrite(
            sourceText, Path.GetDirectoryName(sourceFull)!, Path.GetDirectoryName(targetFull)!);
        foreach (var target in rewritten.BrokenTargets)
            Console.Error.WriteLine($"start: ссылка «{target}» была битой до переезда — оставлена как есть");
        if (!string.Equals(rewritten.Text, sourceText, StringComparison.Ordinal))
            Utf8TextFile.Write(sourceFull, rewritten.Text, hasBom);

        var worktreeGit = new GitClient(worktreePath);
        await worktreeGit.RunAsync(cancellationToken, "mv", issue.RelativePath, targetRelative);

        var staged = (await worktreeGit.RunAsync(cancellationToken, "diff", "--cached", "--name-only"))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        var allowed = new[] { issue.RelativePath, targetRelative };
        if (staged.Any(path => !allowed.Contains(path, StringComparer.Ordinal)))
        {
            throw new StartException(
                2,
                "в индексе есть посторонние изменения — файл задачи перенесён, но коммит не сделан");
        }

        var message = CommitMessage(id);

        await CommitAsync(worktreeGit, worktreePath, message, cancellationToken);
        return targetRelative;
    }

    /// <summary>
    /// Перенос файла задачи уже лежит в индексе (повторный `start` после падения на `index.lock`):
    /// коммитим его, если в индексе нет ничего чужого. Пустой индекс — не ошибка: файл уже в
    /// `In Progress` и закоммичен.
    /// </summary>
    static async Task CommitStagedMoveAsync(
        GitClient worktreeGit,
        string worktreePath,
        string targetRelative,
        string message,
        CancellationToken cancellationToken)
    {
        var staged = (await worktreeGit.RunAsync(cancellationToken, "diff", "--cached", "--name-only"))
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (staged.Count == 0)
            return;

        var fileName = targetRelative[(targetRelative.LastIndexOf('/') + 1)..];
        var allowed = staged.All(path =>
            path.Equals(targetRelative, StringComparison.Ordinal)
            || (path.StartsWith("Issues/", StringComparison.Ordinal)
                && path.EndsWith("/" + fileName, StringComparison.Ordinal)));
        if (!allowed)
            throw new StartException(2, "в индексе есть посторонние изменения — перенос файла задачи не закоммичен");

        await CommitAsync(worktreeGit, worktreePath, message, cancellationToken);
    }

    static bool IsIndexLock(string message) =>
        message.Contains("index.lock", StringComparison.Ordinal);

    static string CommitMessage(IssueId id) =>
        id.Parts.Count > 1
            ? $"{id.Normalized}: подзадача взята в работу (#{id.Parts[0]})"
            : $"{id.Normalized}: задача взята в работу (#{id.Parts[0]})";

    /// <summary>
    /// Коммит переноса файла задачи. `index.lock` в дереве держат и чужие процессы (VS Code, другой
    /// агент): 10 попыток по 100 мс переживают гонку, а после неё — понятная ошибка вместо кода 128
    /// от git (задача 17.1).
    /// </summary>
    internal static async Task CommitAsync(
        GitClient worktreeGit,
        string worktreePath,
        string message,
        CancellationToken cancellationToken)
    {
        var messageFile = Path.Combine(worktreePath, "Temp", "worktree-start-commit.txt");
        Directory.CreateDirectory(Path.GetDirectoryName(messageFile)!);

        await File.WriteAllTextAsync(
            messageFile, message + Environment.NewLine, new UTF8Encoding(false), cancellationToken);
        try
        {
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    await worktreeGit.RunAsync(cancellationToken, "commit", "-F", messageFile);
                    return;
                }
                catch (GitException exception) when (IsIndexLock(exception.Message))
                {
                    if (attempt >= CommitAttempts)
                        throw new StartException(
                            2,
                            $"index.lock занят чужим процессом: {CommitAttempts} попыток не хватило — {exception.Message}");

                    await Task.Delay(CommitRetryDelay, cancellationToken);
                }
            }
        }
        finally
        {
            File.Delete(messageFile);
        }
    }
}
