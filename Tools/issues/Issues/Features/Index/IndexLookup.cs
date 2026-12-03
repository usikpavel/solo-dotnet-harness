using Issues.Core.Features.Locate;

namespace Issues.Features.Index;

/// <summary>
/// Поиск файла задачи по номеру поверх индекса: все деревья сразу, фильтры дерева и очереди.
/// Дерево не угадывается и не зависит от текущего каталога — его печатает индекс.
/// </summary>
public static class IndexLookup
{
    /// <summary>Вхождения номера во всех деревьях; пусто — задачи нет.</summary>
    public static IReadOnlyList<IndexOccurrence> Find(
        IssueIndex index,
        IssueId id,
        string? queue = null,
        string? tree = null)
    {
        var issue = index.Issues.FirstOrDefault(item => item.Id == id.Normalized);
        return issue is null ? [] : Filter(index, issue.Occurrences, queue, tree);
    }

    /// <summary>Фильтры по дереву и очереди; неизвестное дерево — исключение с подсказкой.</summary>
    public static IReadOnlyList<IndexOccurrence> Filter(
        IssueIndex index,
        IReadOnlyList<IndexOccurrence> occurrences,
        string? queue,
        string? tree)
    {
        if (tree is { Length: > 0 })
        {
            var found = TreeResolver.Find(index, tree)
                ?? throw new InvalidOperationException(
                    $"дерево не найдено: «{tree}»; {TreeResolver.Hint(index)}");
            occurrences = occurrences
                .Where(occurrence => string.Equals(occurrence.TreeId, found.Id, StringComparison.Ordinal))
                .ToList();
        }

        if (queue is { Length: > 0 })
        {
            var wanted = IssueLocator.NormalizeQueue(queue);
            occurrences = occurrences
                .Where(occurrence => string.Equals(occurrence.Queue, wanted, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        return occurrences;
    }

    /// <summary>Очереди — каталоги `Issues/` всех деревьев: проверка входа и подсказка в ошибке.</summary>
    public static IReadOnlyList<string> Queues(IssueIndex index)
        => index.Trees
            .Select(tree => Path.Combine(tree.Path, "Issues"))
            .Where(Directory.Exists)
            .SelectMany(Directory.EnumerateDirectories)
            .Select(Path.GetFileName)
            .OfType<string>()
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.Ordinal)
            .ToList();

    /// <summary>Неизвестная очередь — исключение со списком существующих (код 1 в CLI).</summary>
    public static void EnsureQueue(IssueIndex index, string queue)
    {
        var queues = Queues(index);
        var wanted = IssueLocator.NormalizeQueue(queue);
        if (!queues.Contains(wanted, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"очередь не найдена: «{queue}»; есть: {string.Join(", ", queues)}");
        }
    }
}
