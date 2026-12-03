using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Issues.Features.Counter;
using Issues.Core.Features.Locate;

namespace Issues.Features.Index;

/// <summary>
/// Индекс задач по всем рабочим деревьям: одна задача — одно или несколько вхождений (дерево + очередь).
/// Читает рабочие каталоги деревьев, а не `HEAD`: показывается то, что сейчас лежит на диске.
/// </summary>
public static class IssueIndexBuilder
{
    private static readonly Regex NumberedFolder = new(@"^\d+(?:\.\d+)*$", RegexOptions.Compiled);

    /// <summary>Строит индекс по всем деревьям, связанным с деревом <paramref name="anyTreeRoot"/>.</summary>
    public static IssueIndex Build(string anyTreeRoot)
    {
        var trees = WorktreeReader.Read(anyTreeRoot);
        var files = new List<ScannedFile>();
        var warnings = new List<IndexWarning>();

        foreach (var tree in trees)
        {
            files.AddRange(ScanTree(tree, warnings));
        }

        var issues = BuildIssues(files);
        var counter = ReadCounter(trees);
        var maxNumber = issues
            .Select(issue => IssueId.Parse(issue.Id).Number)
            .DefaultIfEmpty(0)
            .Max();

        AddWarnings(issues, counter, maxNumber, warnings);

        var defaultTree = trees.FirstOrDefault(tree => tree.IsDefault) ?? trees.FirstOrDefault();
        var project = defaultTree is null ? "" : new DirectoryInfo(defaultTree.Path).Name;
        var repoPath = defaultTree?.Path ?? Path.GetFullPath(anyTreeRoot);

        return new IssueIndex(trees, issues, counter, maxNumber, project, repoPath, warnings);
    }

    private static IEnumerable<ScannedFile> ScanTree(IndexTree tree, List<IndexWarning> warnings)
    {
        var issuesDir = Path.Combine(tree.Path, "Issues");
        if (!Directory.Exists(issuesDir))
        {
            yield break;
        }

        var dirty = new HashSet<string>(tree.DirtyIssueFiles, StringComparer.OrdinalIgnoreCase);
        foreach (var fullPath in Directory.EnumerateFiles(issuesDir, "*.md", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(issuesDir, fullPath).Replace('\\', '/');
            var segments = relative.Split('/');
            if (segments.Length < 2)
            {
                continue; // COUNTER.md и прочее в корне Issues — не задачи
            }

            var name = Path.GetFileName(fullPath);
            var id = IssueId.FromFileName(name);
            var owner = id is null ? FindOwner(segments) : null;
            if (id is null && owner is null)
            {
                warnings.Add(new IndexWarning(
                    "no-number-file",
                    "файл без номера задачи в каталоге очереди",
                    null,
                    tree.Id,
                    relative));
                continue;
            }

            var bytes = File.ReadAllBytes(fullPath);
            var info = new FileInfo(fullPath);
            yield return new ScannedFile(
                id,
                owner,
                tree.Id,
                segments[0],
                IssueCategories.FromFileName(name),
                relative,
                fullPath,
                IssueFileHash.OfBytes(bytes),
                bytes.Length,
                info.LastWriteTimeUtc,
                dirty.Contains(fullPath),
                Title(bytes, name));
        }
    }

    private static List<IndexIssue> BuildIssues(List<ScannedFile> files)
    {
        var materials = files
            .Where(file => file.Owner is not null)
            .GroupBy(file => file.Owner!.Normalized, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToList(), StringComparer.Ordinal);

        return files
            .Where(file => file.Id is not null)
            .GroupBy(file => file.Id!.Normalized, StringComparer.Ordinal)
            .Select(group => BuildIssue(group.Key, Ordered(group), materials))
            .OrderBy(issue => SortKey(issue.Id), StringComparer.Ordinal)
            .ThenBy(issue => issue.Id, StringComparer.Ordinal)
            .ToList();
    }

    private static IndexIssue BuildIssue(string idText, List<ScannedFile> occurrences, Dictionary<string, List<ScannedFile>> materials)
    {
        var id = IssueId.Parse(idText);
        var category = occurrences
            .OrderByDescending(file => file.ModifiedAt)
            .Select(file => file.Category)
            .FirstOrDefault() ?? IssueCategories.Other;
        var parentId = id.Parts.Count > 1
            ? string.Join('.', id.Parts.Take(id.Parts.Count - 1))
            : null;

        return new IndexIssue(
            idText,
            parentId,
            occurrences[0].Title,
            category,
            occurrences
                .Select(file => new IndexOccurrence(
                    file.TreeId,
                    file.Queue,
                    file.Category,
                    file.RelativePath,
                    file.FullPath,
                    file.Hash,
                    file.Size,
                    file.ModifiedAt,
                    file.IsDirty))
                .ToList(),
            materials.TryGetValue(idText, out var attached)
                ? Ordered(attached)
                    .Select(file => new IndexMaterial(
                        file.TreeId,
                        file.Queue,
                        file.RelativePath,
                        file.FullPath,
                        file.Hash,
                        file.Size,
                        file.ModifiedAt))
                    .ToList()
                : []);
    }

    private static void AddWarnings(List<IndexIssue> issues, int counter, int maxNumber, List<IndexWarning> warnings)
    {
        foreach (var issue in issues)
        {
            foreach (var group in issue.Occurrences.GroupBy(occurrence => occurrence.TreeId, StringComparer.Ordinal))
            {
                var queues = group.Select(occurrence => occurrence.Queue).Distinct(StringComparer.Ordinal).ToList();
                if (queues.Count > 1)
                {
                    warnings.Add(new IndexWarning(
                        "duplicate-in-tree",
                        $"один номер в нескольких очередях дерева: {string.Join(", ", queues)}",
                        issue.Id,
                        group.Key,
                        null));
                }
            }

            var queuesAcrossTrees = issue.Occurrences
                .Select(occurrence => occurrence.Queue)
                .Distinct(StringComparer.Ordinal)
                .Count();
            if (queuesAcrossTrees > 1)
            {
                warnings.Add(new IndexWarning(
                    "queue-differs",
                    "задача лежит в разных очередях разных деревьев",
                    issue.Id,
                    null,
                    null));
            }
        }

        if (maxNumber > counter)
        {
            warnings.Add(new IndexWarning(
                "counter-behind",
                $"максимальный номер {maxNumber} больше счётчика {counter}",
                null,
                null,
                null));
        }
    }

    private static int ReadCounter(IReadOnlyList<IndexTree> trees)
    {
        var defaultTree = trees.FirstOrDefault(tree => tree.IsDefault) ?? trees.FirstOrDefault();
        return defaultTree is null
            ? 0
            : new CounterFile(Path.Combine(defaultTree.Path, "Issues", "COUNTER.md")).ReadOrZero();
    }

    /// <summary>Владелец материала — ближайший каталог с номером задачи (`Issues/очередь/112/112.3/…`).</summary>
    private static IssueId? FindOwner(string[] segments)
    {
        for (var index = segments.Length - 2; index >= 1; index--)
        {
            if (NumberedFolder.IsMatch(segments[index]))
            {
                return IssueId.Parse(segments[index]);
            }
        }

        return null;
    }

    /// <summary>Порядок вхождений: основное дерево, затем по имени дерева, затем по очереди.</summary>
    private static List<ScannedFile> Ordered(IEnumerable<ScannedFile> files)
        => files
            .OrderBy(file => TreeRank(file.TreeId))
            .ThenBy(file => file.TreeId, StringComparer.Ordinal)
            .ThenBy(file => file.Queue, StringComparer.Ordinal)
            .ToList();

    private static int TreeRank(string treeId) => treeId == "default" ? 0 : 1;

    /// <summary>Заголовок — первая строка `# …`; если её нет — имя файла без расширения.</summary>
    private static string Title(byte[] bytes, string fileName)
    {
        foreach (var line in Encoding.UTF8.GetString(bytes).Split('\n'))
        {
            var trimmed = line.TrimEnd('\r').TrimStart();
            if (trimmed.StartsWith("# ", StringComparison.Ordinal))
            {
                return trimmed[2..].Trim();
            }
        }

        return Path.GetFileNameWithoutExtension(fileName);
    }

    /// <summary>Ключ порядка: 112.3.10 → 0112.0003.0010 (по числам, а не по строкам).</summary>
    private static string SortKey(string idText)
        => string.Join('.', IssueId.Parse(idText).Parts
            .Select(part => part.ToString("D4", CultureInfo.InvariantCulture)));

    private sealed record ScannedFile(
        IssueId? Id,
        IssueId? Owner,
        string TreeId,
        string Queue,
        string Category,
        string RelativePath,
        string FullPath,
        string Hash,
        long Size,
        DateTime ModifiedAt,
        bool IsDirty,
        string Title);
}
