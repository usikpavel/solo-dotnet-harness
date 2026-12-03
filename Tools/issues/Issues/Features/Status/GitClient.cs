using System.Globalization;
using System.Text.RegularExpressions;
using Issues.Common;

namespace Issues.Features.Status;

/// <summary>Факты из git: коммиты по номерам задач, ветки и влитые ветки.</summary>
public sealed class GitClient(string repoRoot)
{
    public GitInfo Read(string baseBranch)
    {
        var log = Run("log", "--all", "--no-merges", "--date=short", "--pretty=format:%ad%x09%s");
        var branches = SplitLines(Run("branch", "--list", "issue/*", "--format=%(refname:short)"));
        var merged = SplitLines(Run("branch", "--merged", baseBranch, "--list", "issue/*", "--format=%(refname:short)"));
        var current = Run("branch", "--show-current").Trim();
        return new GitInfo(ParseLog(log), branches, merged, current);
    }

    /// <summary>
    /// Разбор `git log --pretty=format:%ad%x09%s`: считаем коммиты по `(#NNN)`.
    /// Log идёт от новых к старым, поэтому первая дата для номера — последняя.
    /// </summary>
    public static Dictionary<int, CommitStat> ParseLog(string log)
    {
        var commits = new Dictionary<int, CommitStat>();
        foreach (var line in log.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = line.Split('\t', 2);
            if (parts.Length < 2)
            {
                continue;
            }

            foreach (Match match in Regex.Matches(parts[1], @"\(#(\d+)\)"))
            {
                if (!int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
                {
                    continue;
                }

                if (commits.TryGetValue(number, out var stat))
                {
                    commits[number] = stat with { Count = stat.Count + 1 };
                }
                else
                {
                    commits[number] = new CommitStat(1, parts[0]);
                }
            }
        }

        return commits;
    }

    private string Run(params string[] args) => GitCommand.Run(repoRoot, args);

    private static string[] SplitLines(string text)
        => text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
