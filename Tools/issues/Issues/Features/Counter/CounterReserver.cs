using System.Text;
using Issues.Common;
using Issues.Features.Index;

namespace Issues.Features.Counter;

/// <summary>Результат операции над счётчиком: новое значение, прежнее, дерево и ветка записи, коммит (null — менять нечего).</summary>
public sealed record CounterChange(int Number, int Previous, string Tree, string Branch, string? Commit);

/// <summary>Состояние счётчика: последний номер, максимум по всем деревьям и номер, который будет выдан.</summary>
public sealed record CounterState(int Counter, int MaxNumber, int Next);

/// <summary>Отказ операции над счётчиком — текст для агента (MCP отдаёт его полем, а не падением).</summary>
public sealed record CounterError(string Error);

/// <summary>
/// Централизованный счётчик номеров: файл один — `Issues/COUNTER.md` основного дерева, и чтение, и запись
/// идут туда, из какого бы дерева ни вызвали. Номер выдаётся под межпроцессной блокировкой с учётом
/// **всех** рабочих деревьев и сразу коммитится в `dev`; ветки задач `COUNTER.md` не трогают, поэтому
/// при мерже нет конфликта по счётчику.
/// </summary>
public static class CounterReserver
{
    private const string CounterRelativePath = "Issues/COUNTER.md";
    private const string BaseBranch = "dev";
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(60);

    /// <summary>Выдаёт следующий номер: max(счётчик, максимум номеров во всех деревьях) + 1.</summary>
    public static CounterChange Reserve(string anyTreeRoot)
    {
        var tree = DefaultTree(anyTreeRoot);
        using var counterLock = CounterLock.Acquire(tree.Path, LockTimeout);
        var (fresh, index, counter) = FreshState(tree.Path);
        var number = Math.Max(index.Counter, index.MaxNumber) + 1;
        counter.Write(number);
        var commit = CommitCounter(fresh.Path, $"Счётчик: зарезервирован номер {number}");
        return new CounterChange(number, index.Counter, fresh.Id, fresh.Branch, commit);
    }

    /// <summary>Поднимает счётчик до максимума номеров по всем деревьям; новых номеров не выдаёт.</summary>
    public static CounterChange Sync(string anyTreeRoot)
    {
        var tree = DefaultTree(anyTreeRoot);
        using var counterLock = CounterLock.Acquire(tree.Path, LockTimeout);
        var (fresh, index, counter) = FreshState(tree.Path);
        if (index.MaxNumber <= index.Counter)
        {
            return new CounterChange(index.Counter, index.Counter, fresh.Id, fresh.Branch, null);
        }

        counter.Write(index.MaxNumber);
        var commit = CommitCounter(fresh.Path, $"Счётчик: поднят до {index.MaxNumber} по максимуму номеров в деревьях");
        return new CounterChange(index.MaxNumber, index.Counter, fresh.Id, fresh.Branch, commit);
    }

    /// <summary>Ручная запись номера (восстановление счётчика) — только основное дерево на `dev`.</summary>
    public static CounterChange Set(string anyTreeRoot, int value)
    {
        var tree = DefaultTree(anyTreeRoot);
        using var counterLock = CounterLock.Acquire(tree.Path, LockTimeout);
        var (fresh, _, counter) = FreshState(tree.Path);
        var current = counter.Read();
        if (value == current)
        {
            return new CounterChange(value, current, fresh.Id, fresh.Branch, null);
        }

        counter.Write(value);
        var commit = CommitCounter(fresh.Path, $"Счётчик: записан номер {value}");
        return new CounterChange(value, current, fresh.Id, fresh.Branch, commit);
    }

    /// <summary>Счётчик основного дерева и максимум номеров по всем деревьям — то, что показывает `counter get`.</summary>
    public static CounterState State(string anyTreeRoot)
    {
        var index = IssueIndexBuilder.Build(anyTreeRoot);
        return new CounterState(index.Counter, index.MaxNumber, Math.Max(index.Counter, index.MaxNumber) + 1);
    }

    /// <summary>Ключ блокировки — путь основного дерева: он один у всех вызовов, из какого бы дерева ни звали.</summary>
    private static IndexTree DefaultTree(string anyTreeRoot)
        => WorktreeReader.Read(anyTreeRoot).FirstOrDefault(tree => tree.IsDefault)
            ?? throw new InvalidOperationException("в репозитории нет основного рабочего дерева (git worktree list пуст)");

    /// <summary>
    /// Состояние под блокировкой: индекс пересобирается заново, чтобы видеть резерв, сделанный другим процессом,
    /// пока мы ждали блокировку. Запись — только в основное дерево на `dev`: номер один на все ветки.
    /// </summary>
    private static (IndexTree Tree, IssueIndex Index, CounterFile Counter) FreshState(string anyTreeRoot)
    {
        var index = IssueIndexBuilder.Build(anyTreeRoot);
        var tree = index.Trees.FirstOrDefault(item => item.IsDefault)
            ?? throw new InvalidOperationException("в репозитории нет основного рабочего дерева (git worktree list пуст)");
        if (!string.Equals(tree.Branch, BaseBranch, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"счётчик правится только в основном дереве на ветке «{BaseBranch}», "
                + $"а дерево «{tree.Path}» сейчас на ветке «{tree.Branch}»");
        }

        EnsureCounterClean(tree.Path);
        return (tree, index, new CounterFile(Path.Combine(tree.Path, CounterRelativePath)));
    }

    /// <summary>Чужая незакоммиченная правка COUNTER.md попала бы в наш коммит — отказываем и просим разобрать.</summary>
    private static void EnsureCounterClean(string treePath)
    {
        var status = GitCommand.Run(treePath, "status", "--porcelain", "--", CounterRelativePath).Trim();
        if (status.Length > 0)
        {
            throw new InvalidOperationException(
                $"COUNTER.md в основном дереве изменён ({status}) — сначала закоммитьте или откатите правку");
        }
    }

    /// <summary>Один файл, один коммит: сообщение через файл, чтобы кириллица не зависела от консоли.</summary>
    private static string CommitCounter(string treePath, string message)
    {
        var messagePath = Path.Combine(Path.GetTempPath(), $"issues-counter-{Guid.NewGuid():N}.txt");
        try
        {
            File.WriteAllText(messagePath, message, new UTF8Encoding(false));
            GitCommand.Run(treePath, "add", "--", CounterRelativePath);
            GitCommand.Run(treePath, "commit", "-q", "-F", messagePath, "--", CounterRelativePath);
            return message;
        }
        finally
        {
            try
            {
                File.Delete(messagePath);
            }
            catch (IOException)
            {
                // Временный файл сообщения: не удалился — не повод валить операцию.
            }
        }
    }
}
