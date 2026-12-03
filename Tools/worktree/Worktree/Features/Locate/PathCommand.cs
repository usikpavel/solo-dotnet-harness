using System.Globalization;
using Microsoft.Extensions.Logging;
using Tools.Common.Text;
using Worktree.Common;
using Worktree.Features.Status;

namespace Worktree.Features.Locate;

/// <summary>Результат `path --json`: путь и та же ветка — для аргумента `root` Serena.</summary>
public sealed record PathResult(int Id, string Path, string? Branch, string Root, WorktreeState State);

/// <summary>
/// `path &lt;NNN&gt;`: находит рабочее дерево задачи по номеру в ветке (`issue/NNN-...`) или в имени
/// каталога (`NNN-...`). Номер подзадачи (NNN.M) относится к дереву задачи NNN.
/// </summary>
public static class PathCommand
{
    public static async Task<int> ExecuteAsync(
        string repoRoot,
        string baseBranch,
        string? worktreesRoot,
        string number,
        bool json,
        ILogger logger,
        CancellationToken cancellationToken)
    {
        if (!TryParseNumber(number, out var id))
        {
            Console.Error.WriteLine($"worktree: неверный номер задачи: «{number}» (ожидается 188 или 188.2)");
            return 1;
        }

        var scanner = new WorktreeScanner(new GitClient(repoRoot, logger), baseBranch);
        var snapshot = await scanner.ReadAsync(worktreesRoot, includeSerena: false, cancellationToken);

        var found = snapshot.Worktrees
            .Where(worktree => !worktree.IsDefault)
            .Where(worktree => worktree.IssueNumber == id || DirectoryStartsWith(worktree.Path, id))
            .ToList();

        if (found.Count == 0)
        {
            Console.Error.WriteLine($"worktree: рабочее дерево задачи {id} не найдено");
            return 3;
        }

        if (found.Count > 1)
        {
            Console.Error.WriteLine($"worktree: задача {id} найдена в нескольких деревьях:");
            foreach (var worktree in found)
            {
                Console.Error.WriteLine($"  {worktree.Path}");
            }

            return 3;
        }

        var target = found[0];
        if (json)
        {
            Console.WriteLine(JsonOutput.Serialize(
                new PathResult(id, target.Path, target.Branch, target.Path, target.State)));
            return 0;
        }

        ConsoleOutput.Write(ConsoleOutput.Lines(
        [
            $"path={target.Path}",
            $"branch={target.Branch ?? "(detached)"}",
            $"root={target.Path}",
            $"state={WorktreeStateClassifier.ToText(target.State)}",
        ]));
        return 0;
    }

    private static bool TryParseNumber(string text, out int number)
    {
        var value = text.Trim().TrimStart('#');
        var head = value.Split('.')[0];
        return int.TryParse(head, NumberStyles.None, CultureInfo.InvariantCulture, out number);
    }

    private static bool DirectoryStartsWith(string path, int id)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        var prefix = id.ToString(CultureInfo.InvariantCulture);
        return name.Equals(prefix, StringComparison.Ordinal)
               || name.StartsWith(prefix + "-", StringComparison.Ordinal);
    }
}
