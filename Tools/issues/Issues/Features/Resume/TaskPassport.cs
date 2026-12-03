using System.Globalization;
using System.Text.Json.Serialization;
using Issues.Common;
using Issues.Core.Features.Locate;
using Issues.Features.Index;

namespace Issues.Features.Resume;

/// <summary>Вхождение файла задачи: дерево, очередь, путь и признаки — как в индексе.</summary>
public sealed record PassportOccurrence(
    string TreeId,
    string Queue,
    string RelativePath,
    string FullPath,
    string Hash,
    bool IsDirty);

/// <summary>Подзадача задачи: номер, очередь свежего вхождения и путь в своём дереве.</summary>
public sealed record PassportSubtask(string Id, string Queue, string Path);

/// <summary>Материал задачи — файл в её каталоге, не являющийся файлом задачи.</summary>
public sealed record PassportMaterial(string TreeId, string RelativePath, string FullPath);

/// <summary>Предупреждение индекса, относящееся к номеру.</summary>
public sealed record PassportWarning(string Kind, string Message, string? Tree, string? Path);

/// <summary>Коммит ветки задачи по конвенции `(#NNN)`.</summary>
public sealed record PassportCommit(string Hash, string Subject);

/// <summary>
/// Паспорт задачи: где лежит, какая ветка, насколько ушла от `dev`, коммиты задачи и правки `Issues/`.
/// Текст задачи не содержит — только путь.
/// </summary>
public sealed record TaskPassport(
    string Id,
    string Title,
    string Category,
    string? Tree,
    string? Branch,
    int? Ahead,
    int? Behind,
    IReadOnlyList<PassportOccurrence> Occurrences,
    IReadOnlyList<PassportSubtask> Subtasks,
    IReadOnlyList<PassportMaterial> Materials,
    IReadOnlyList<PassportCommit> Commits,
    int Counter,
    IReadOnlyList<PassportWarning> Warnings,
    string Path,
    bool HasDirtyIssueFiles,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? DiffStat = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? DirtyIssueFiles = null);

/// <summary>Сборка паспорта из индекса и git; ничего в дереве не меняет.</summary>
public static class TaskPassportBuilder
{
    private const int CommitLimit = 5;

    public static TaskPassport? Build(IssueIndex index, IssueId id, bool full, string baseBranch = "dev")
    {
        var issue = index.Issues.FirstOrDefault(item => item.Id == id.Normalized);
        if (issue is null)
        {
            return null;
        }

        var ordered = issue.Occurrences.OrderBy(occurrence => QueueRank(occurrence.Queue)).ToList();
        var taskOccurrence = ordered.FirstOrDefault();
        var tree = taskOccurrence is null
            ? null
            : index.Trees.FirstOrDefault(item => string.Equals(item.Id, taskOccurrence.TreeId, StringComparison.Ordinal));

        var warnings = index.Warnings
            .Where(warning => string.Equals(warning.Issue, id.Normalized, StringComparison.Ordinal))
            .Select(warning => new PassportWarning(warning.Kind, warning.Message, warning.Tree, warning.Path))
            .ToList();

        int? ahead = null;
        int? behind = null;
        var commits = new List<PassportCommit>();
        IReadOnlyList<string>? diffStat = null;

        if (tree is not null)
        {
            try
            {
                (behind, ahead) = ReadAheadBehind(tree.Path, baseBranch);
                commits = ReadCommits(tree.Path, baseBranch, id.Number, full);
                if (full)
                {
                    diffStat = ReadDiffStat(tree.Path, baseBranch);
                }
            }
            catch (InvalidOperationException ex)
            {
                warnings.Add(new PassportWarning(
                    "no-base",
                    $"git: {ex.Message} — ahead/behind и коммиты не посчитаны",
                    tree.Id,
                    null));
            }
        }

        var path = tree is null || taskOccurrence is null
            ? string.Empty
            : RelativeTo(tree.Path, taskOccurrence.FullPath);

        return new TaskPassport(
            issue.Id,
            issue.Title,
            issue.Category,
            tree?.Id,
            tree?.Branch,
            ahead,
            behind,
            ordered.Select(occurrence => new PassportOccurrence(
                occurrence.TreeId,
                occurrence.Queue,
                RelativeTo(index, occurrence),
                occurrence.FullPath,
                occurrence.Hash,
                occurrence.IsDirty)).ToList(),
            Subtasks(index, id, tree?.Id),
            issue.Materials
                .Select(material => new PassportMaterial(
                    material.TreeId,
                    RelativeTo(index, material.TreeId, material.FullPath),
                    material.FullPath))
                .ToList(),
            commits,
            index.Counter,
            warnings,
            path,
            tree?.DirtyIssueFiles.Count > 0,
            diffStat,
            full && tree is not null
                ? tree.DirtyIssueFiles.Select(file => RelativeTo(tree.Path, file)).ToList()
                : null);
    }

    /// <summary>Дерево задачи: `In Progress`, затем `Review`, затем остальные — порядок индекса сохраняется.</summary>
    private static int QueueRank(string queue)
        => queue switch
        {
            "In Progress" => 0,
            "Review" => 1,
            _ => 2,
        };

    private static (int Behind, int Ahead) ReadAheadBehind(string treePath, string baseBranch)
    {
        var output = GitCommand.Run(treePath, "rev-list", "--left-right", "--count", $"{baseBranch}...HEAD");
        var parts = output.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return parts.Length < 2
            ? (0, 0)
            : (int.Parse(parts[0], CultureInfo.InvariantCulture), int.Parse(parts[1], CultureInfo.InvariantCulture));
    }

    private static List<PassportCommit> ReadCommits(string treePath, string baseBranch, int number, bool full)
    {
        var args = new List<string>
        {
            "log",
            $"{baseBranch}..HEAD",
            $"--grep=(#{number})",
            "--fixed-strings",
            "--format=%h %s",
        };
        if (!full)
        {
            args.Add("-n");
            args.Add(CommitLimit.ToString(CultureInfo.InvariantCulture));
        }

        return GitCommand
            .Run(treePath, args.ToArray())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .Select(line => line.Split(' ', 2))
            .Where(parts => parts.Length == 2)
            .Select(parts => new PassportCommit(parts[0], parts[1]))
            .ToList();
    }

    private static List<string> ReadDiffStat(string treePath, string baseBranch)
        => GitCommand
            .Run(treePath, "diff", "--stat", $"{baseBranch}...HEAD")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(line => line.TrimEnd('\r'))
            .ToList();

    /// <summary>Подзадача: копия из дерева задачи, иначе — свежая по очереди (In Progress → Review).</summary>
    private static List<PassportSubtask> Subtasks(IssueIndex index, IssueId id, string? treeId)
        => index.Issues
            .Where(issue => string.Equals(issue.ParentId, id.Normalized, StringComparison.Ordinal))
            .Select(issue => Subtask(index, issue, treeId))
            .ToList();

    private static PassportSubtask Subtask(IssueIndex index, IndexIssue issue, string? treeId)
    {
        var occurrences = issue.Occurrences.OrderBy(occurrence => QueueRank(occurrence.Queue)).ToList();
        var occurrence = occurrences
                .FirstOrDefault(item => string.Equals(item.TreeId, treeId, StringComparison.Ordinal))
            ?? occurrences.FirstOrDefault();

        return new PassportSubtask(
            issue.Id,
            occurrence?.Queue ?? "?",
            occurrence is null ? string.Empty : RelativeTo(index, occurrence));
    }

    private static string RelativeTo(IssueIndex index, IndexOccurrence occurrence)
        => RelativeTo(index, occurrence.TreeId, occurrence.FullPath);

    private static string RelativeTo(IssueIndex index, string treeId, string fullPath)
    {
        var tree = index.Trees.FirstOrDefault(item => string.Equals(item.Id, treeId, StringComparison.Ordinal));
        return tree is null ? fullPath : RelativeTo(tree.Path, fullPath);
    }

    private static string RelativeTo(string treePath, string fullPath)
        => Path.GetRelativePath(treePath, fullPath).Replace('\\', '/');
}
