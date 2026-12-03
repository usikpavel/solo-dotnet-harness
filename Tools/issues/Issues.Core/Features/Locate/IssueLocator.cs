using Tools.Common.Text;

namespace Issues.Core.Features.Locate;

public sealed record LocatedIssue(
    string Id,
    int Number,
    string Category,
    string Queue,
    string Name,
    string RelativePath,
    string FullPath);

/// <summary>
/// Поиск файла задачи/подзадачи по номеру во всех очередях Issues/**. Сопоставление — по префиксу
/// имени файла, без чтения содержимого; имена с кириллицей возвращаются как есть.
/// </summary>
public static class IssueLocator
{
    public static IReadOnlyList<LocatedIssue> Find(string repoRoot, IssueId id, string? queue = null)
    {
        var issuesDir = Path.Combine(repoRoot, "Issues");
        if (!Directory.Exists(issuesDir))
        {
            return [];
        }

        var queueDirs = Directory
            .EnumerateDirectories(issuesDir)
            .OrderBy(dir => Path.GetFileName(dir), StringComparer.Ordinal)
            .ToList();

        if (queue is not null)
        {
            var wanted = NormalizeQueue(queue);
            var match = queueDirs.FirstOrDefault(dir =>
                string.Equals(Path.GetFileName(dir), wanted, StringComparison.OrdinalIgnoreCase));
            if (match is null)
            {
                throw new InvalidOperationException(
                    $"очередь не найдена: «{queue}»; есть: {string.Join(", ", queueDirs.Select(Path.GetFileName))}");
            }

            queueDirs = [match];
        }

        var result = new List<LocatedIssue>();
        foreach (var queueDir in queueDirs)
        {
            foreach (var file in Directory.EnumerateFiles(queueDir, "*.md", SearchOption.AllDirectories))
            {
                var name = Path.GetFileName(file);
                var fileId = IssueId.FromFileName(name);
                if (fileId is null || !string.Equals(fileId.Normalized, id.Normalized, StringComparison.Ordinal))
                {
                    continue;
                }

                result.Add(new LocatedIssue(
                    fileId.Normalized,
                    fileId.Number,
                    IssueCategories.FromFileName(name),
                    Path.GetFileName(queueDir),
                    name,
                    Path.GetRelativePath(repoRoot, file).Replace('\\', '/'),
                    file));
            }
        }

        return result
            .OrderBy(issue => issue.Queue, StringComparer.Ordinal)
            .ThenBy(issue => issue.RelativePath, StringComparer.Ordinal)
            .ToList();
    }

    public static string Read(LocatedIssue issue) => Utf8TextFile.Read(issue.FullPath).Text;

    /// <summary>Имя очереди без учёта регистра и разделителей: `in-progress`, `in_progress` → `In Progress`.</summary>
    public static string NormalizeQueue(string queue)
        => queue.Trim().Replace('-', ' ').Replace('_', ' ');
}
