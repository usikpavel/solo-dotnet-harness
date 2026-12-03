using System.Globalization;
using System.Text.RegularExpressions;

namespace Worktree.Common;

/// <summary>Дерево задачи NNN держит ветку другой задачи: номер в каталоге и в ветке расходятся.</summary>
public sealed record TaskBranchMismatch(int Requested, int Actual, string Branch, string Path);

/// <summary>
/// Номер задачи в выгруженной ветке (`issue/NNN-…`) и в имени каталога дерева (`NNN-…`): git не хранит
/// связи «ветка создана из этого дерева», поэтому единственный признак принадлежности — соглашение об
/// именах. Если половины нет (каталог назван иначе, ветка не `issue/…`), расхождение не определяется —
/// не угадываем.
/// </summary>
public static class TaskBranchIdentity
{
    private static readonly Regex TaskInDirectory = new(@"^(\d+)(?:-|$)", RegexOptions.Compiled);

    /// <summary>Номер задачи в имени каталога дерева; null — каталог назван не по номеру.</summary>
    public static int? DirectoryNumber(string path)
    {
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
        var match = TaskInDirectory.Match(name);
        return match.Success
               && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
            ? number
            : null;
    }

    /// <summary>
    /// Расхождение: выгруженная ветка принадлежит другой задаче. null — всё сходится или определить нельзя.
    /// </summary>
    public static TaskBranchMismatch? Find(int requested, string branch, string path)
    {
        var actual = GitFacts.IssueNumber(branch);
        if (actual is null || actual == requested)
        {
            return null;
        }

        return new TaskBranchMismatch(requested, actual.Value, branch, path);
    }
}
