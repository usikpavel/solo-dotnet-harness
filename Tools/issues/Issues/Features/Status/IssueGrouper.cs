namespace Issues.Features.Status;

public sealed record IssueGroup(
    int Number,
    IReadOnlyList<IssueFile> Files,
    int Subtasks,
    int Commits,
    string Last,
    bool HasBranch,
    bool Merged);

public static class IssueGrouper
{
    public static List<IssueGroup> Group(IEnumerable<IssueFile> files)
    {
        return files
            .GroupBy(file => file.Number)
            .Select(group =>
            {
                var sorted = group.OrderBy(file => file.SortKey, StringComparer.Ordinal).ToList();
                var first = sorted[0];
                return new IssueGroup(
                    group.Key,
                    sorted,
                    sorted.Count(file => file.Sub > 0),
                    first.Commits,
                    first.Last,
                    first.HasBranch,
                    first.Merged);
            })
            .OrderBy(group => group.Number)
            .ToList();
    }
}
