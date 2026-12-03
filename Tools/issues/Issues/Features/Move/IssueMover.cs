using Issues.Common;
using Issues.Features.Index;
using Issues.Core.Features.Locate;
using Tools.Common.Text;

namespace Issues.Features.Move;

/// <summary>
/// Запрос перемещения: одно дерево, одна очередь, подтверждённая версия файла.
/// <paramref name="ExpectedHash"/> не обязателен для чистого файла; <paramref name="Force"/> снимает проверку.
/// </summary>
public sealed record MoveRequest(
    string Number,
    string Tree,
    string To,
    string? ExpectedHash,
    bool Commit,
    bool Force = false);

/// <summary>Что перемещено: номер, дерево, пути до и после (относительно `Issues/`) и сообщение коммита.</summary>
public sealed record MoveResult(string Number, string Tree, string From, string To, string? Commit);

/// <summary>Отказ перемещения: причина и вхождения задачи, чтобы выбрать дерево.</summary>
public sealed record MoveFailure(string Error, IReadOnlyList<MoveVariant> Variants);

/// <summary>Вхождение задачи: дерево, очередь, путь (относительно `Issues/`).</summary>
public sealed record MoveVariant(string TreeId, string Queue, string Path);

/// <summary>Отказ перемещения: те же коды возврата, что у команд, плюс вхождения задачи.</summary>
public sealed class IssueMoveException(string message, IReadOnlyList<MoveVariant> variants, int code = 1)
    : IssueCommandException(message, code)
{
    public IReadOnlyList<MoveVariant> Variants { get; } = variants;
}

/// <summary>
/// Перемещение файла задачи между очередями **одного** дерева: `git mv`, проверка ожидаемого хеша и чистоты
/// файла, один коммит с одной строкой. Другие деревья не трогаются, основное дерево — не исключение.
/// </summary>
public static class IssueMover
{
    public static MoveResult Move(string anyTreeRoot, MoveRequest request)
    {
        var id = ParseId(request.Number);
        var index = IssueIndexBuilder.Build(anyTreeRoot);
        var issue = index.Issues.FirstOrDefault(item => item.Id == id.Normalized)
            ?? throw new IssueMoveException($"задача {id.Normalized} не найдена", [], 2);
        var tree = TreeResolver.Find(index, request.Tree)
            ?? throw new IssueMoveException(
                $"дерево «{request.Tree}» не найдено; {TreeResolver.Hint(index)}",
                Variants(issue),
                2);
        var occurrences = issue.Occurrences
            .Where(occurrence => string.Equals(occurrence.TreeId, tree.Id, StringComparison.Ordinal))
            .ToList();
        if (occurrences.Count == 0)
        {
            throw new IssueMoveException($"в дереве «{tree.Id}» задачи {id.Normalized} нет", Variants(issue), 2);
        }

        if (occurrences.Count > 1)
        {
            throw new IssueMoveException(
                $"задача {id.Normalized} лежит в нескольких очередях дерева «{tree.Id}»: "
                + $"{string.Join(", ", occurrences.Select(occurrence => occurrence.Queue))} — разберите вручную",
                Variants(issue),
                2);
        }

        var occurrence = occurrences[0];
        var targetQueue = TargetQueue(tree.Path, request.To);
        if (string.Equals(occurrence.Queue, targetQueue, StringComparison.Ordinal))
        {
            throw new IssueMoveException($"задача {id.Normalized} уже в очереди «{targetQueue}»", []);
        }

        if (!request.Force)
        {
            EnsureConfirmed(id, occurrence, request.ExpectedHash);
        }

        var targetRelative = TargetRelativePath(occurrence.RelativePath, targetQueue);
        var fromArgument = "Issues/" + occurrence.RelativePath;
        var toArgument = "Issues/" + targetRelative;
        var toPath = Path.Combine(tree.Path, "Issues", targetRelative.Replace('/', Path.DirectorySeparatorChar));
        if (File.Exists(toPath))
        {
            throw new IssueMoveException($"файл уже существует: {toArgument}", []);
        }

        var fromInHead = IsInHead(tree.Path, fromArgument);
        var renameSource = StagedRenameSource(tree.Path, fromArgument);
        Directory.CreateDirectory(Path.GetDirectoryName(toPath)!);

        var sourcePath = Path.Combine(
            tree.Path, "Issues", occurrence.RelativePath.Replace('/', Path.DirectorySeparatorChar));
        var (sourceText, hasBom) = Utf8TextFile.Read(sourcePath);
        var rewritten = RelativeLinks.Rewrite(
            sourceText, Path.GetDirectoryName(sourcePath)!, Path.GetDirectoryName(toPath)!);
        foreach (var target in rewritten.BrokenTargets)
            Console.Error.WriteLine($"move: ссылка «{target}» была битой до переезда — оставлена как есть");
        if (!string.Equals(rewritten.Text, sourceText, StringComparison.Ordinal))
            Utf8TextFile.Write(sourcePath, rewritten.Text, hasBom);

        var inbound = InboundLinks.RewriteTree(tree.Path, sourcePath, toPath);

        GitCommand.Run(tree.Path, "mv", "--", fromArgument, toArgument);
        if (!request.Commit)
        {
            return new MoveResult(id.Normalized, tree.Id, occurrence.RelativePath, targetRelative, null);
        }

        var message = $"{id.Normalized}: файл задачи → {targetQueue} (#{id.Number})";
        var paths = new List<string> { toArgument };
        if (fromInHead)
            paths.Add(fromArgument);
        if (renameSource is not null)
            paths.Add(renameSource);

        paths.AddRange(inbound.Select(file => file.RelativePath));

        try
        {
            GitCommit.Paths(tree.Path, message, paths.ToArray());
        }
        catch (Exception commitError)
        {
            try
            {
                GitCommand.Run(tree.Path, "mv", "--", toArgument, fromArgument);
                if (!string.Equals(rewritten.Text, sourceText, StringComparison.Ordinal))
                    Utf8TextFile.Write(sourcePath, sourceText, hasBom);
                InboundLinks.Restore(inbound);
            }
            catch (Exception rollbackError)
            {
                throw new IssueMoveException(
                    $"коммит переезда не удался ({commitError.Message}), откат тоже: {rollbackError.Message}",
                    []);
            }

            throw;
        }

        return new MoveResult(id.Normalized, tree.Id, occurrence.RelativePath, targetRelative, message);
    }

    /// <summary>
    /// Путь есть в `HEAD`: после `git mv` его удаление войдёт в коммит через pathspec. У файла, добавленного
    /// только в индекс, удалять из `HEAD` нечего.
    /// </summary>
    private static bool IsInHead(string treePath, string path)
    {
        try
        {
            GitCommand.Run(treePath, "cat-file", "-e", $"HEAD:{path}");
            return true;
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Исходное имя файла, переименованного до переезда: в индексе стоит `R <было> -> <from>`.
    /// `git status -z` печатает пару «новое\0старое» — вторым элементом идёт исходный путь.
    /// </summary>
    private static string? StagedRenameSource(string treePath, string path)
    {
        // Без pathspec: с ограничением пути git не видит пары переименования.
        var records = GitCommand.Run(treePath, "status", "--porcelain", "-z", "--untracked-files=no")
            .Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < records.Length; index++)
        {
            var record = records[index];
            if (record.Length < 4)
                continue;

            var status = record[..2];
            if (!status.Contains('R') && !status.Contains('C'))
                continue;

            if (!string.Equals(record[3..], path, StringComparison.Ordinal))
                continue;

            return index + 1 < records.Length ? records[index + 1] : null;
        }

        return null;
    }

    private static IssueId ParseId(string text)
    {
        try
        {
            return IssueId.Parse(text);
        }
        catch (ArgumentException ex)
        {
            throw new IssueMoveException(ex.Message, []);
        }
    }

    private static IReadOnlyList<MoveVariant> Variants(IndexIssue issue)
        => issue.Occurrences
            .Select(occurrence => new MoveVariant(occurrence.TreeId, occurrence.Queue, occurrence.RelativePath))
            .ToList();

    /// <summary>
    /// Канонические очереди `Issues/` из `AGENTS.md`: пустой каталог git не хранит, поэтому в свежем
    /// worktree очереди может не быть — `move` создаёт её при первом переезде.
    /// </summary>
    private static readonly string[] KnownQueues =
        ["Immediately", "Backlog", "In Progress", "Review", "Delayed", "Declined", "Done"];

    /// <summary>
    /// Очередь ищется среди каталогов `Issues/` этого дерева; имя возвращается в каноническом виде.
    /// Канонической очереди может не быть в свежем worktree — каталог создаётся перед `git mv`.
    /// </summary>
    private static string TargetQueue(string treePath, string to)
    {
        var requested = to.Trim();
        var issuesDir = Path.Combine(treePath, "Issues");
        var queues = Directory.Exists(issuesDir)
            ? Directory.GetDirectories(issuesDir)
                .Select(Path.GetFileName)
                .Where(name => name is not null)
                .Select(name => name!)
                .OrderBy(name => name, StringComparer.Ordinal)
                .ToList()
            : [];
        return queues.FirstOrDefault(name => string.Equals(name, requested, StringComparison.OrdinalIgnoreCase))
            ?? KnownQueues.FirstOrDefault(name => string.Equals(name, requested, StringComparison.OrdinalIgnoreCase))
            ?? throw new IssueMoveException(
                $"очередь «{to}» не найдена в дереве: {string.Join(", ", queues)}",
                []);
    }

    /// <summary>`Backlog/100. …md` → `Review/100. …md`; подзадача `In Progress/189/189.3. …md` сохраняет подкаталог.</summary>
    private static string TargetRelativePath(string relativePath, string targetQueue)
    {
        var segments = relativePath.Split('/');
        segments[0] = targetQueue;
        return string.Join('/', segments);
    }

    /// <summary>
    /// Версия файла подтверждена: явным хешем или чистотой файла. У чистого содержимое совпадает с `HEAD`,
    /// поэтому хеш берётся с диска — ручной `Get-FileHash` не нужен. Изменённый файл переносим только
    /// с явным хешем (агент видел именно это содержимое) или с `--force`.
    /// </summary>
    private static void EnsureConfirmed(IssueId id, IndexOccurrence occurrence, string? expectedHash)
    {
        if (expectedHash is { Length: > 0 })
        {
            if (!string.Equals(occurrence.Hash, expectedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new IssueMoveException(
                    $"не совпал хеш: ожидался {expectedHash}, сейчас {occurrence.Hash} — файл изменился, "
                    + "перечитайте задачу и повторите (409)",
                    [],
                    4);
            }

            return;
        }

        if (occurrence.IsDirty)
        {
            throw new IssueMoveException(
                "файл изменён (незакоммиченная правка) — подтвердите версию явным --expected-hash "
                + $"(sha256 из `issues show {id.Normalized} --hash`) или переносите с --force",
                []);
        }
    }

}
