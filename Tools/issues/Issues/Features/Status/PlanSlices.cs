using System.Text.RegularExpressions;
using Issues.Core.Features.Locate;

namespace Issues.Features.Status;

/// <summary>Слайс из «Порядка выполнения» родителя, для которого в дереве нет файла задачи.</summary>
public sealed record MissingSlice(string ParentPath, string Id);

/// <summary>
/// План задачи: строка таблицы «Порядок выполнения» с номером `NNN.M` — это подзадача, у неё должен быть
/// файл в дереве. Иначе работа может быть сделана без файла задачи (случай 186.3.1).
/// </summary>
public static partial class PlanSlices
{
    [GeneratedRegex(@"^\[?(\d+(?:\.\d+)+)\]?")]
    private static partial Regex FirstCellId();

    /// <summary>Слайсы очереди, для которых нет файла ни в одной очереди дерева.</summary>
    public static IReadOnlyList<MissingSlice> Missing(string issuesDir, string queue)
    {
        var result = new List<MissingSlice>();
        var dir = Path.Combine(issuesDir, queue);
        if (!Directory.Exists(dir))
        {
            return result;
        }

        var existing = ExistingIds(issuesDir);
        foreach (var file in Directory.EnumerateFiles(dir, "*.md", SearchOption.AllDirectories))
        {
            var own = IssueId.FromFileName(Path.GetFileName(file));
            if (own is null)
            {
                continue;
            }

            var relative = Path.GetRelativePath(dir, file).Replace('\\', '/');
            foreach (var id in PlannedIds(file, own).Where(id => !existing.Contains(id)))
            {
                result.Add(new MissingSlice(relative, id));
            }
        }

        return result;
    }

    /// <summary>Номера слайсов из таблицы под заголовком «Порядок выполнения».</summary>
    private static IEnumerable<string> PlannedIds(string path, IssueId own)
    {
        var rows = new List<(bool Linked, string Id)>();
        var inSection = false;
        foreach (var line in File.ReadLines(path))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('#'))
            {
                inSection = trimmed.TrimStart('#').Trim()
                    .StartsWith("Порядок выполнения", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inSection || !trimmed.StartsWith('|'))
            {
                continue;
            }

            var cells = trimmed.Split('|');
            if (cells.Length < 3)
            {
                continue;
            }

            var cell = cells[1].Trim().Trim('`', ' ');
            var match = FirstCellId().Match(cell);
            if (!match.Success)
            {
                continue;
            }

            var id = IssueId.Parse(match.Groups[1].Value).Normalized;
            if (id.StartsWith(own.Normalized + ".", StringComparison.Ordinal))
            {
                rows.Add((cell.Contains("](", StringComparison.Ordinal), id));
            }
        }

        // Таблица из шагов (`178.1`, `186.4.1`) — не список подзадач: ссылок на файлы в ней нет.
        return rows.Any(row => row.Linked) ? rows.Select(row => row.Id) : [];
    }

    private static HashSet<string> ExistingIds(string issuesDir)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (!Directory.Exists(issuesDir))
        {
            return ids;
        }

        foreach (var file in Directory.EnumerateFiles(issuesDir, "*.md", SearchOption.AllDirectories))
        {
            var id = IssueId.FromFileName(Path.GetFileName(file));
            if (id is not null)
            {
                ids.Add(id.Normalized);
            }
        }

        return ids;
    }
}
