using System.Globalization;
using Issues.Features.Status;

namespace Issues.Features.Review;

/// <summary>
/// Маркер готовности в разделе «Состояние работ»: его видит `issues status --strict`, по нему решается,
/// объявлена ли задача сданной. В остальном тексте задачи маркер только упоминается.
/// </summary>
public static class ReviewMarker
{
    public const string Section = "Состояние работ";

    /// <summary>Добавить маркер в конец раздела; маркер уже стоит — текст не меняется.</summary>
    public static (string Text, bool Added) Ensure(string text, string? note, DateOnly date)
    {
        var newline = text.Contains("\r\n", StringComparison.Ordinal) ? "\r\n" : "\n";
        var lines = text.Replace("\r\n", "\n").Split('\n').ToList();
        var marker = MarkerLine(note, date);
        var heading = lines.FindIndex(IsSectionHeading);
        if (heading < 0)
        {
            var trimmed = text.TrimEnd('\n', '\r');
            return ($"{trimmed}{newline}{newline}## {Section}{newline}{newline}{marker}{newline}", true);
        }

        var end = lines.FindIndex(heading + 1, line => line.TrimStart().StartsWith('#'));
        if (end < 0)
            end = lines.Count;

        for (var index = heading + 1; index < end; index++)
        {
            if (lines[index].Contains(IssueScanner.ReadyForReviewMarker, StringComparison.Ordinal))
                return (text, false);
        }

        var lastContent = end - 1;
        while (lastContent > heading && lines[lastContent].Trim().Length == 0)
            lastContent--;

        lines.InsertRange(lastContent + 1, [string.Empty, marker]);
        return (string.Join(newline, lines), true);
    }

    private static string MarkerLine(string? note, DateOnly date)
    {
        var day = date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture);
        return note is { Length: > 0 }
            ? $"{IssueScanner.ReadyForReviewMarker} {day}: {note}"
            : $"{IssueScanner.ReadyForReviewMarker} {day}";
    }

    private static bool IsSectionHeading(string line)
    {
        var trimmed = line.TrimStart();
        if (!trimmed.StartsWith('#'))
            return false;

        return trimmed.TrimStart('#').Trim().StartsWith(Section, StringComparison.OrdinalIgnoreCase);
    }
}
