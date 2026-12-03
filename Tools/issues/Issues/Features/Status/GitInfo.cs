namespace Issues.Features.Status;

public sealed record CommitStat(int Count, string LastDate);

public sealed record GitInfo(
    IReadOnlyDictionary<int, CommitStat> Commits,
    IReadOnlyList<string> Branches,
    IReadOnlyList<string> MergedBranches,
    string CurrentBranch);
