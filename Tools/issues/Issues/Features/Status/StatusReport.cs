using System.Text;
using Issues.Core.Features.Locate;

namespace Issues.Features.Status;

/// <summary>Текстовый отчёт status. Формат сохранён совместимым с прежним скриптом.</summary>
public static class StatusReport
{
    public static string Build(
        string baseBranch,
        string currentBranch,
        IReadOnlyList<IssueGroup> inProgress,
        IReadOnlyList<IssueFile> reviewFiles,
        IReadOnlyList<IssueGroup> review,
        int counter,
        int maxIssue)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"== Issues status (base: {baseBranch}, branch: {currentBranch}) ==");
        sb.AppendLine();

        var toReview = inProgress
            .Where(group => group.Commits > 0)
            .OrderByDescending(group => group.Last, StringComparer.Ordinal)
            .ThenBy(group => group.Number)
            .ToList();

        sb.AppendLine("[In Progress -> Issues/Review?]  commits for the task exist, files are still in Issues/In Progress:");
        if (toReview.Count > 0)
        {
            WriteTasks(sb, toReview);
        }
        else
        {
            sb.AppendLine("  (none)");
        }

        var silent = inProgress.Where(group => group.Commits == 0 && !group.Merged).ToList();
        if (silent.Count > 0)
        {
            sb.AppendLine($"  no commits yet: {string.Join(", ", silent.Select(group => group.Number))}");
        }

        sb.AppendLine();
        sb.AppendLine($"[Review] {reviewFiles.Count} file(s) in {review.Count} task(s) - waiting for the author");
        var reviewMerged = review.Where(group => group.Merged).Select(group => group.Number).ToList();
        if (reviewMerged.Count > 0)
        {
            sb.AppendLine($"  branch is already in {baseBranch} (review passed -> Issues/Done): {string.Join(", ", reviewMerged)}");
        }

        var counterState = counter < maxIssue
            ? "STALE, run Tools\\issues\\run.cmd counter sync"
            : "ok";
        sb.AppendLine($"[counter] {counter}, max issue number in Issues: {maxIssue}  {counterState}");
        sb.AppendLine();
        var filesToReview = toReview.Sum(group => group.Files.Count);
        sb.AppendLine($"summary: {toReview.Count} task(s) / {filesToReview} file(s) to check in Issues/In Progress, counter {counterState}");

        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    /// <summary>
    /// Файлы в In Progress, которые уже готовы: маркер ревью или запись «сделано» у подзадачи без
    /// активных вложенных подзадач. Родитель, у которого слайсы ещё в работе, готовым не считается.
    /// </summary>
    public static IReadOnlyList<IssueFile> StrictFailures(IReadOnlyList<IssueFile> files)
    {
        var ids = files
            .Select(file => IssueId.FromFileName(file.Name)?.Normalized)
            .OfType<string>()
            .ToHashSet(StringComparer.Ordinal);

        return files
            .Where(file => file.ReadyForReview || IsDoneSubtask(file, ids))
            .ToList();
    }

    private static bool IsDoneSubtask(IssueFile file, HashSet<string> ids)
    {
        var id = IssueId.FromFileName(file.Name);
        return file.WorkDone
            && id is { Parts.Count: > 1 }
            && !ids.Any(other => other != id.Normalized
                && other.StartsWith(id.Normalized + ".", StringComparison.Ordinal));
    }

    /// <summary>Текст для `status --strict`: что не переехало и как переехать.</summary>
    public static string BuildStrictFailures(IReadOnlyList<IssueFile> files)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[strict] работа готова, а файл ещё в Issues/In Progress:");
        foreach (var file in files)
        {
            var reason = file.ReadyForReview
                ? "есть [готово к ревью]"
                : "в «Состоянии работ» сказано «сделано», маркера нет";
            sb.AppendLine($"  {file.RelativePath} — {reason}");
        }
        sb.AppendLine("Переезд: Tools\\issues\\run.cmd review <NNN[.M]> --tree <дерево>");
        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    /// <summary>Текст про слайсы плана без файла задачи.</summary>
    public static string BuildMissingSlices(IReadOnlyList<MissingSlice> missing)
    {
        var sb = new StringBuilder();
        sb.AppendLine("[strict] слайсы из «Порядка выполнения» без файла задачи:");
        foreach (var slice in missing)
        {
            sb.AppendLine($"  {slice.ParentPath}: {slice.Id} — файла {slice.Id}.* нет");
        }

        sb.AppendLine("Заведите файл подзадачи в каталоге задачи: Issues/<очередь>/<NNN>/<NNN.M>. …md");
        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    private static void WriteTasks(StringBuilder sb, IReadOnlyList<IssueGroup> groups)
    {
        foreach (var group in groups)
        {
            var branch = group.HasBranch ? "yes" : "no";
            var mergedText = group.Merged ? "merged=yes" : "merged=no";

            if (group.Files.Count == 1)
            {
                sb.AppendLine(
                    $"  {group.Number,-4} commits={group.Commits,-3} last={group.Last}  branch={branch,-4} {mergedText,-10} {group.Files[0].RelativePath}");
                continue;
            }

            sb.AppendLine(
                $"  {group.Number,-4} commits={group.Commits,-3} last={group.Last}  branch={branch,-4} {mergedText,-10} {group.Files.Count} file(s) (1 task + {group.Subtasks} subtask(s)):");
            foreach (var file in group.Files)
            {
                sb.AppendLine($"         {file.RelativePath}");
            }
        }
    }
}
