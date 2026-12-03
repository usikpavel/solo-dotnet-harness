using System.Globalization;
using System.Text.RegularExpressions;

namespace Issues.Core.Features.Locate;

/// <summary>
/// Номер задачи: 36, 036 и #36 — один и тот же номер; подзадачи — 112.3, 112.3.1.
/// Сравнение идёт по нормализованным числам, поэтому ведущие нули не важны.
/// </summary>
public sealed record IssueId(int Number, IReadOnlyList<int> Parts)
{
    private static readonly Regex IdPattern = new(@"^\d+(?:\.\d+)*$", RegexOptions.Compiled);
    private static readonly Regex FilePrefix = new(@"^(\d+(?:\.\d+)*)\.", RegexOptions.Compiled);

    public string Normalized => string.Join('.', Parts);

    public static IssueId Parse(string text)
    {
        var value = text.Trim();
        if (value.StartsWith('#'))
        {
            value = value[1..];
        }

        if (!IdPattern.IsMatch(value))
        {
            throw new ArgumentException($"неверный номер задачи: «{text}» (ожидается 36, 036 или 112.3.1)");
        }

        var parts = value
            .Split('.')
            .Select(part => int.Parse(part, CultureInfo.InvariantCulture))
            .ToArray();

        return new IssueId(parts[0], parts);
    }

    /// <summary>Номер из имени файла: «036. Refactor …md» → 36, «112.3.10. …md» → 112.3.10.</summary>
    public static IssueId? FromFileName(string name)
    {
        var match = FilePrefix.Match(name);
        return match.Success ? Parse(match.Groups[1].Value) : null;
    }
}
