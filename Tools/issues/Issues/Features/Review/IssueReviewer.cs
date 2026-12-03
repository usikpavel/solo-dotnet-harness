using Issues.Common;
using Issues.Core.Features.Locate;
using Issues.Features.Index;
using Issues.Features.Move;
using Issues.Features.Status;
using Tools.Common.Text;

namespace Issues.Features.Review;

/// <summary>Запрос сдачи: номер, дерево и короткая строка после маркера.</summary>
public sealed record ReviewRequest(string Number, string Tree, string? Note);

/// <summary>Что сделано: пути до и после, признак маркера, коммиты и остатки strict.</summary>
public sealed record ReviewResult(
    string Number,
    string Tree,
    string From,
    string To,
    bool MarkerAdded,
    string? Commit,
    string? MoveCommit,
    IReadOnlyList<string> StrictFailures);

/// <summary>
/// Сдача задачи одной командой: маркер готовности в «Состояние работ», перенос файла в `Review`,
/// коммиты (маркер и переезд) и проверка `status --strict` по дереву.
/// </summary>
public static class IssueReviewer
{
    const string InProgressQueue = "In Progress";
    const string ReviewQueue = "Review";

    public static ReviewResult Review(string anyTreeRoot, ReviewRequest request)
    {
        var id = ParseId(request.Number);
        var index = IssueIndexBuilder.Build(anyTreeRoot);
        var issue = index.Issues.FirstOrDefault(item => item.Id == id.Normalized)
            ?? throw new IssueCommandException($"задача {id.Normalized} не найдена", 2);
        var tree = TreeResolver.Find(index, request.Tree)
            ?? throw new IssueCommandException(
                $"дерево «{request.Tree}» не найдено; {TreeResolver.Hint(index)}",
                2);
        var occurrences = issue.Occurrences
            .Where(occurrence => string.Equals(occurrence.TreeId, tree.Id, StringComparison.Ordinal))
            .ToList();
        if (occurrences.Count == 0)
            throw new IssueCommandException($"в дереве «{tree.Id}» задачи {id.Normalized} нет", 2);
        if (occurrences.Count > 1)
        {
            throw new IssueCommandException(
                $"задача {id.Normalized} лежит в нескольких очередях дерева «{tree.Id}»: "
                + $"{string.Join(", ", occurrences.Select(occurrence => occurrence.Queue))} — разберите вручную",
                2);
        }

        var occurrence = occurrences[0];
        if (!string.Equals(occurrence.Queue, InProgressQueue, StringComparison.OrdinalIgnoreCase))
        {
            throw new IssueCommandException(
                $"задача {id.Normalized} в очереди «{occurrence.Queue}», а сдают из «{InProgressQueue}»");
        }

        var (text, hasBom) = Utf8TextFile.Read(occurrence.FullPath);
        var (updated, added) = ReviewMarker.Ensure(text, request.Note, DateOnly.FromDateTime(DateTime.Now));
        if (added)
            Utf8TextFile.Write(occurrence.FullPath, updated, hasBom);

        string? commit = null;
        if (added || occurrence.IsDirty)
        {
            var relative = "Issues/" + occurrence.RelativePath;
            GitCommand.Run(tree.Path, "add", "--", relative);
            commit = $"{id.Normalized}: файл задачи — готово к ревью (#{id.Number})";
            GitCommit.Paths(tree.Path, commit, relative);
        }

        var move = IssueMover.Move(anyTreeRoot, new MoveRequest(id.Normalized, tree.Id, ReviewQueue, null, Commit: true));

        return new ReviewResult(
            id.Normalized,
            tree.Id,
            move.From,
            move.To,
            added,
            commit,
            move.Commit,
            StrictFailures(tree.Path));
    }

    /// <summary>Файлы с маркером, оставшиеся в `In Progress` этого дерева — после сдачи их быть не должно.</summary>
    private static IReadOnlyList<string> StrictFailures(string treePath)
    {
        var issuesDir = Path.Combine(treePath, "Issues");
        var git = new GitClient(treePath).Read("dev");
        var files = IssueScanner.Scan(issuesDir, InProgressQueue, git);
        return StatusReport.StrictFailures(files)
            .Select(file => file.RelativePath)
            .Concat(PlanSlices.Missing(issuesDir, InProgressQueue)
                .Select(slice => $"{slice.ParentPath}: {slice.Id}"))
            .ToList();
    }

    private static IssueId ParseId(string text)
    {
        try
        {
            return IssueId.Parse(text);
        }
        catch (ArgumentException ex)
        {
            throw new IssueCommandException(ex.Message);
        }
    }
}
