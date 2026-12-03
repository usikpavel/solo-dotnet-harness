using Worktree.Common;

namespace Worktree.Features.Status;

/// <summary>Поиск рабочего дерева задачи среди связанных деревьев (основное не возвращается).</summary>
public static class WorktreeLookup
{
    public static GitWorktreeEntry? FindTask(IReadOnlyList<GitWorktreeEntry> entries, int taskNumber)
    {
        for (var index = 1; index < entries.Count; index++)
        {
            var entry = entries[index];
            if (GitFacts.IssueNumber(entry.Branch) == taskNumber)
            {
                return entry;
            }

            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(entry.Path));
            if (name.Equals(taskNumber.ToString(), StringComparison.Ordinal)
                || name.StartsWith(taskNumber + "-", StringComparison.Ordinal))
            {
                return entry;
            }
        }

        return null;
    }
}
