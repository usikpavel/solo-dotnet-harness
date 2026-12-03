using Issues.Common;
using Tools.Common.Text;

namespace Issues.Features.Review;

/// <summary>Команда review: сдача одной задачей — маркер, перенос в Review, коммиты, strict.</summary>
public static class ReviewCommands
{
    public static int Run(string repoRoot, string number, string? tree, string? note)
    {
        if (tree is not { Length: > 0 })
        {
            Console.Error.WriteLine("review: нужен --tree (дерево задачи)");
            return 1;
        }

        try
        {
            var result = IssueReviewer.Review(repoRoot, new ReviewRequest(number, tree, note));
            ConsoleOutput.Write(ConsoleOutput.Lines(
            [
                $"review: {result.Number}",
                $"tree: {result.Tree}",
                $"from: {result.From}",
                $"to: {result.To}",
                result.MarkerAdded ? "marker: added" : "marker: present",
                result.Commit is null ? "commit: none" : $"commit: {result.Commit}",
                result.MoveCommit is null ? "move: staged" : $"move: {result.MoveCommit}",
            ]));
            if (result.StrictFailures.Count == 0)
            {
                Console.WriteLine("strict: ok");
                return 0;
            }

            Console.Error.WriteLine("review: strict — файлы с маркером ещё в In Progress:");
            foreach (var failure in result.StrictFailures)
                Console.Error.WriteLine($"  {failure}");

            return 1;
        }
        catch (IssueCommandException ex)
        {
            Console.Error.WriteLine($"review: {ex.Message}");
            return ex.Code;
        }
    }
}
