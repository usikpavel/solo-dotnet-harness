using System.Text.RegularExpressions;

namespace DotnetBuild.Features.Output;

/// <summary>
/// Отбор строк из вывода `dotnet`: ошибки сборки (по `--warnings` — и предупреждения), итоговые строки
/// и, для тестов, только упавшие тесты с тремя кадрами стека.
/// </summary>
public static class OutputFilter
{
    static readonly Regex AnyIssue = new(@":\s(error|warning)\s[A-Z]+\d{3,}", RegexOptions.Compiled);
    static readonly Regex ErrorIssue = new(@":\serror\s[A-Z]+\d{3,}", RegexOptions.Compiled);
    static readonly Regex SummaryLine = new(@"^\s*\d+\s+(Error|Warning)\(s\)$", RegexOptions.Compiled);
    // MTP/TUnit печатает «Test run summary: Passed!/Failed! - …», VSTest — «Passed!/Failed! - …».
    static readonly Regex TestSummary = new(@"^\s*(Test run summary:\s*)?(Passed|Failed)!\s+-", RegexOptions.Compiled);
    static readonly Regex FailedTest = new(@"^(Failed\s+\S|failed\s+\S)", RegexOptions.Compiled);
    static readonly Regex RestoreHint = new(@"NETSDK1004|assets file|NU1\d{3}|MSB1009", RegexOptions.Compiled);

    public static IReadOnlyList<string> BuildIssues(IReadOnlyList<string> lines, bool withWarnings)
    {
        var pattern = withWarnings ? AnyIssue : ErrorIssue;
        return lines.Where(line => pattern.IsMatch(line)).Distinct(StringComparer.Ordinal).ToList();
    }

    public static IReadOnlyList<string> Summary(IReadOnlyList<string> lines) =>
        lines.Where(line =>
                SummaryLine.IsMatch(line)
                || line.StartsWith("Build succeeded", StringComparison.Ordinal)
                || line.StartsWith("Build FAILED", StringComparison.Ordinal)
                || TestSummary.IsMatch(line))
            .ToList();

    /// <summary>
    /// Оставляет итоговые строки, ошибки, отсутствие подходящих тестов и блоки упавших тестов:
    /// имя теста, текст ошибки и не более трёх кадров стека.
    /// </summary>
    public static IReadOnlyList<string> FailedTests(IReadOnlyList<string> lines)
    {
        var kept = new List<string>();
        var inFailure = false;
        var inStack = false;
        var frames = 0;

        foreach (var line in lines)
        {
            var text = line.Trim();

            if (TestSummary.IsMatch(line))
            {
                kept.Add(text);
                inFailure = false;
                continue;
            }

            if (ErrorIssue.IsMatch(line) || line.Contains("No test matches", StringComparison.Ordinal))
            {
                kept.Add(text);
                continue;
            }

            if (text.StartsWith("In process file artifacts produced:", StringComparison.Ordinal))
            {
                inFailure = false;
                continue;
            }

            if (FailedTest.IsMatch(text))
            {
                inFailure = true;
                inStack = false;
                frames = 0;
                kept.Add(string.Empty);
                kept.Add(text);
                continue;
            }

            if (!inFailure)
                continue;

            if (text.StartsWith("Stack Trace:", StringComparison.Ordinal))
            {
                inStack = true;
                kept.Add("  " + text);
                continue;
            }

            if (inStack)
            {
                if (text.StartsWith("at ", StringComparison.Ordinal) && frames < 3)
                {
                    kept.Add("  " + text);
                    frames++;
                }

                continue;
            }

            if (text.Length > 0)
                kept.Add("  " + text);
        }

        return kept;
    }

    /// <summary>Похоже ли, что сборка упала из-за неполного restore (подсказка агенту).</summary>
    public static bool LooksLikeMissingRestore(IReadOnlyList<string> lines) =>
        lines.Any(line => RestoreHint.IsMatch(line));
}
