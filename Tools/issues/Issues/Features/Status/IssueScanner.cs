using System.Globalization;
using System.Text.RegularExpressions;
using Issues.Core.Features.Locate;

namespace Issues.Features.Status;

public sealed record IssueFile(
    int Number,
    string Name,
    string RelativePath,
    string SortKey,
    int Sub,
    int Commits,
    string Last,
    bool HasBranch,
    bool Merged,
    bool ReadyForReview = false,
    bool WorkDone = false);

/// <summary>Файлы очереди Issues/<queue>/**/*.md с фактами из git.</summary>
public static partial class IssueScanner
{
    /// <summary>Маркер сдачи: файл объявлен готовым к ревью.</summary>
    public const string ReadyForReviewMarker = "[готово к ревью]";


    [GeneratedRegex(@"^(\d+)\.")]
    private static partial Regex NumberPrefix();

    [GeneratedRegex(@"^(\d+(?:\.\d+)*)\.")]
    private static partial Regex SortNumber();

    public static List<IssueFile> Scan(string issuesDir, string queue, GitInfo git)
    {
        var dir = Path.Combine(issuesDir, queue);
        if (!Directory.Exists(dir))
        {
            return [];
        }

        var result = new List<IssueFile>();
        foreach (var file in Directory.EnumerateFiles(dir, "*.md", SearchOption.AllDirectories))
        {
            var name = Path.GetFileName(file);
            var match = NumberPrefix().Match(name);
            if (!match.Success
                || !int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number))
            {
                continue;
            }

            var numberText = number.ToString(CultureInfo.InvariantCulture);
            var branch = git.Branches.FirstOrDefault(b => b.StartsWith($"issue/{numberText}-", StringComparison.Ordinal));
            var hasBranch = branch is not null;

            var commits = 0;
            var last = "-";
            if (git.Commits.TryGetValue(number, out var stat))
            {
                commits = stat.Count;
                last = stat.LastDate;
            }

            var rest = name[match.Length..];
            var subMatch = NumberPrefix().Match(rest);
            var sub = subMatch.Success
                      && int.TryParse(subMatch.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var s)
                ? s
                : 0;

            var relative = Path.GetRelativePath(dir, file).Replace('\\', '/');
            var state = ReadState(file, IssueId.FromFileName(name));
            result.Add(new IssueFile(
                number,
                name,
                relative,
                SortKey(name),
                sub,
                commits,
                last,
                hasBranch,
                hasBranch && git.MergedBranches.Contains(branch!, StringComparer.Ordinal),
                state.Ready,
                state.Done));
        }

        return result;
    }

    /// <summary>
    /// Готовность объявляют в разделе «Состояние работ»: в остальном тексте маркер упоминают, описывая
    /// процесс, и такое упоминание не значит, что задача сдана.
    /// </summary>
    private static (bool Ready, bool Done) ReadState(string path, IssueId? own)
    {
        var ready = false;
        var done = false;
        var inStateSection = false;
        foreach (var line in File.ReadLines(path))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith('#'))
            {
                inStateSection = trimmed.TrimStart('#').Trim()
                    .StartsWith("Состояние работ", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (!inStateSection)
            {
                continue;
            }

            if (trimmed.Contains(ReadyForReviewMarker, StringComparison.Ordinal))
            {
                ready = true;
            }

            if (!done && IsOwnDoneClaim(trimmed, own))
            {
                done = true;
            }
        }

        return (ready, done);
    }

    private static readonly string[] DoneWords = ["сделаны", "сделано", "сделана"];
    private static readonly string[] NotDoneWords = ["не сделано", "не сделана", "частично"];

    /// <summary>
    /// «Сделано» относится к самому файлу, если в строке `[факт]` нет чужого номера задачи: запись
    /// родителя о слайсе не означает, что готов сам родитель.
    /// </summary>
    private static bool IsOwnDoneClaim(string line, IssueId? own)
    {
        var text = line.TrimStart('`');
        if (!text.StartsWith("[факт]", StringComparison.Ordinal))
        {
            return false;
        }

        if (!IsDoneStatement(text)
            || NotDoneWords.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return IdInText().Matches(text)
            .Select(match => match.Value)
            .All(id => id == own?.Normalized);
    }

    /// <summary>
    /// «Сделано: …» — подпункт выполнен, а не задача целиком; готовность — «сделано», «сделано.», «сделано,
    /// коммит …» без двоеточия сразу после слова.
    /// </summary>
    private static bool IsDoneStatement(string text)
    {
        foreach (var word in DoneWords)
        {
            var index = text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                continue;
            }

            var after = index + word.Length;
            while (after < text.Length && text[after] == ' ')
            {
                after++;
            }

            if (after >= text.Length || text[after] != ':')
            {
                return true;
            }
        }

        return false;
    }

    [GeneratedRegex(@"(?<![\d.])\d{1,3}(?:\.\d{1,3})+(?![\d.])")]
    private static partial Regex IdInText();

    /// <summary>Максимальный номер задачи по именам файлов Issues/**/*.md.</summary>
    public static int FindMaxIssueNumber(string issuesDir)
    {
        if (!Directory.Exists(issuesDir))
        {
            return 0;
        }

        var max = 0;
        foreach (var file in Directory.EnumerateFiles(issuesDir, "*.md", SearchOption.AllDirectories))
        {
            var match = NumberPrefix().Match(Path.GetFileName(file));
            if (match.Success
                && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
                && number > max)
            {
                max = number;
            }
        }

        return max;
    }

    /// <summary>Ключ порядка: 112.3.10 → 0112.0003.0010 (по числам, а не по строкам).</summary>
    public static string SortKey(string name)
    {
        var match = SortNumber().Match(name);
        if (!match.Success)
        {
            return name;
        }

        return string.Join('.', match.Groups[1].Value
            .Split('.')
            .Select(part => int.Parse(part, CultureInfo.InvariantCulture).ToString("D4", CultureInfo.InvariantCulture)));
    }
}
