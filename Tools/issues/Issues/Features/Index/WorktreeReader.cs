using Issues.Common;

namespace Issues.Features.Index;

/// <summary>
/// Рабочие деревья из `git worktree list --porcelain` и правки файлов задач в каждом.
/// Первая запись списка — основное дерево (это гарантирует git).
/// </summary>
public static class WorktreeReader
{
    public static IReadOnlyList<IndexTree> Read(string anyTreeRoot)
    {
        var blocks = Parse(GitCommand.Run(anyTreeRoot, "worktree", "list", "--porcelain"));
        var trees = new List<IndexTree>();
        for (var index = 0; index < blocks.Count; index++)
        {
            if (!blocks[index].TryGetValue("worktree", out var value))
            {
                continue;
            }

            var path = Path.GetFullPath(value);
            var branch = blocks[index].TryGetValue("branch", out var reference)
                ? reference.Replace("refs/heads/", "", StringComparison.Ordinal)
                : "(detached)";
            var isDefault = index == 0;
            trees.Add(new IndexTree(
                isDefault ? "default" : new DirectoryInfo(path).Name,
                path,
                branch,
                isDefault,
                DirtyIssueFiles(path)));
        }

        return trees;
    }

    private static List<Dictionary<string, string>> Parse(string porcelain)
    {
        var blocks = new List<Dictionary<string, string>>();
        var current = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var line in porcelain.Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.Length == 0)
            {
                if (current.Count > 0)
                {
                    blocks.Add(current);
                    current = new Dictionary<string, string>(StringComparer.Ordinal);
                }

                continue;
            }

            var space = line.IndexOf(' ');
            var key = space < 0 ? line : line[..space];
            current[key] = space < 0 ? string.Empty : line[(space + 1)..];
        }

        if (current.Count > 0)
        {
            blocks.Add(current);
        }

        return blocks;
    }

    /// <summary>Отслеживаемые и новые файлы под Issues/ — по `git status --porcelain -z` этого дерева.</summary>
    private static IReadOnlyList<string> DirtyIssueFiles(string treePath)
    {
        if (!Directory.Exists(Path.Combine(treePath, "Issues")))
        {
            return [];
        }

        var output = GitCommand.Run(treePath, "status", "--porcelain", "-z", "--", "Issues");
        var result = new List<string>();
        var records = output.Split('\0', StringSplitOptions.RemoveEmptyEntries);
        for (var index = 0; index < records.Length; index++)
        {
            var record = records[index];
            if (record.Length < 4)
            {
                continue;
            }

            var status = record[..2];
            var relative = record[3..].Replace('/', Path.DirectorySeparatorChar);
            if (status.Contains('R') || status.Contains('C'))
            {
                index++; // следующий элемент -z-формата — исходный путь переименования
            }

            result.Add(Path.GetFullPath(Path.Combine(treePath, relative)));
        }

        return result;
    }
}
