using Issues.Features.Index;
using Issues.Core.Features.Locate;
using Tools.Common.Text;

namespace Issues.Features.Mcp;

/// <summary>Фильтр списка задач: дерево, очередь, номер, подстрока заголовка.</summary>
public sealed record IssueListFilter(
    string? Tree,
    string? Queue,
    string? Number,
    string? Text,
    string? Category = null);

/// <summary>Вариант вхождения — чтобы агент выбрал дерево, когда задача есть в нескольких.</summary>
public sealed record OccurrenceVariant(string TreeId, string Queue, string Path);

/// <summary>Содержимое одного файла задачи.</summary>
public sealed record IssueContent(
    string Id,
    string Title,
    string Category,
    string TreeId,
    string Queue,
    string Path,
    string Hash,
    string Content);

/// <summary>Результат `show`: либо содержимое, либо причина отказа и варианты дерева.</summary>
public sealed record IssueContentResult(
    IssueContent? Content,
    IReadOnlyList<OccurrenceVariant> Variants,
    string? Error);

/// <summary>Сводка проблем индекса — то, что нужно решить человеку.</summary>
public sealed record IssueCheckResult(
    int Counter,
    int MaxNumber,
    IReadOnlyList<IndexWarning> Warnings);

/// <summary>Чтение задач поверх индекса: без MCP-протокола, поэтому проверяется тестами напрямую.</summary>
public static class IssueQueries
{
    public static IReadOnlyList<IndexIssue> List(IssueIndex index, IssueListFilter filter)
    {
        var issues = index.Issues.AsEnumerable();
        if (filter.Number is { Length: > 0 })
        {
            var id = IssueId.Parse(filter.Number).Normalized;
            issues = issues.Where(issue =>
                string.Equals(issue.Id, id, StringComparison.Ordinal)
                || string.Equals(issue.ParentId, id, StringComparison.Ordinal));
        }

        if (filter.Tree is { Length: > 0 })
        {
            issues = issues.Where(issue =>
                issue.Occurrences.Any(occurrence =>
                    string.Equals(occurrence.TreeId, filter.Tree, StringComparison.OrdinalIgnoreCase)));
        }

        if (filter.Queue is { Length: > 0 })
        {
            issues = issues.Where(issue =>
                issue.Occurrences.Any(occurrence =>
                    string.Equals(occurrence.Queue, filter.Queue, StringComparison.OrdinalIgnoreCase)));
        }

        if (filter.Text is { Length: > 0 })
        {
            issues = issues.Where(issue =>
                issue.Title.Contains(filter.Text, StringComparison.OrdinalIgnoreCase)
                || issue.Id.Contains(filter.Text, StringComparison.Ordinal));
        }

        if (filter.Category is { Length: > 0 })
        {
            var category = IssueCategories.Normalize(filter.Category);
            issues = issues.Where(issue =>
                string.Equals(issue.Category, category, StringComparison.OrdinalIgnoreCase));
        }

        return issues.ToList();
    }

    public static IssueContentResult Show(IssueIndex index, string number, string? tree)
    {
        IssueId id;
        try
        {
            id = IssueId.Parse(number);
        }
        catch (ArgumentException ex)
        {
            return new IssueContentResult(null, [], ex.Message);
        }

        var issue = index.Issues.FirstOrDefault(item => item.Id == id.Normalized);
        if (issue is null)
        {
            return new IssueContentResult(null, [], $"задача {id.Normalized} не найдена");
        }

        var occurrences = tree is { Length: > 0 }
            ? issue.Occurrences
                .Where(occurrence => string.Equals(occurrence.TreeId, tree, StringComparison.OrdinalIgnoreCase))
                .ToList()
            : issue.Occurrences.ToList();

        if (occurrences.Count == 0)
        {
            return new IssueContentResult(
                null,
                Variants(issue),
                $"в дереве «{tree}» задачи {id.Normalized} нет");
        }

        if (occurrences.Count > 1)
        {
            return new IssueContentResult(
                null,
                Variants(issue),
                $"задача {id.Normalized} есть в нескольких деревьях — укажите tree");
        }

        var occurrence = occurrences[0];
        var content = Utf8TextFile.Read(occurrence.FullPath).Text;
        return new IssueContentResult(
            new IssueContent(
                issue.Id,
                issue.Title,
                issue.Category,
                occurrence.TreeId,
                occurrence.Queue,
                occurrence.FullPath,
                occurrence.Hash,
                content),
            [],
            null);
    }

    private static IReadOnlyList<OccurrenceVariant> Variants(IndexIssue issue)
        => issue.Occurrences
            .Select(occurrence => new OccurrenceVariant(occurrence.TreeId, occurrence.Queue, occurrence.FullPath))
            .ToList();
}
