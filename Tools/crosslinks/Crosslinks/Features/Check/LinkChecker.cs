using System.Text.RegularExpressions;

namespace Crosslinks.Features.Check;

/// <summary>Недоработка в одном README: строка (если известна) и что не так.</summary>
public sealed record ReadmeProblem(int? Line, string Message);

/// <summary>
/// Проверка одного README на кросс-ссылку: у потребителя — плашка с версией и ссылка в тексте,
/// у зависимости — строка «Used by …» или «Используется в …» со ссылкой на потребителя и без плашки
/// потребителя: плашки ставятся только на зависимости, которые репозиторий использует.
/// </summary>
public static class LinkChecker
{
    const string ShieldsBadgePrefix = "https://img.shields.io/badge/";

    static readonly Regex BadgePattern = new(
        @"\[!\[[^\]]*\]\((?<image>https://img\.shields\.io/badge/[^)\s]+)\)\]\((?<link>[^)\s]+)\)",
        RegexOptions.Compiled);

    static readonly Regex LinkPattern = new(
        @"\]\((?<url>[^)\s]+)\)",
        RegexOptions.Compiled);

    static readonly Regex UsedByEnglish = new(
        @"\bused\s+by\b",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    static readonly Regex UsedByRussian = new(
        @"используется\s+в",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static IReadOnlyList<ReadmeProblem> CheckConsumer(
        string text,
        string dependency,
        string dependencyUrl,
        string expectedVersion)
    {
        var problems = new List<ReadmeProblem>();
        var badges = BadgePattern.Matches(text)
            .Where(match => PointsTo(match.Groups["link"].Value, dependencyUrl))
            .ToArray();

        if (badges.Length == 0)
        {
            problems.Add(new ReadmeProblem(null, $"нет плашки {dependency} со ссылкой на {dependencyUrl}"));
        }
        else
        {
            foreach (var badge in badges)
            {
                var image = badge.Groups["image"].Value;
                var version = ParseBadgeVersion(image, dependency);
                if (version is null)
                {
                    problems.Add(new ReadmeProblem(
                        LineAt(text, badge.Index),
                        $"плашка {dependency}: не разобрать версию из {image}"));
                    continue;
                }

                if (!string.Equals(version, expectedVersion, StringComparison.Ordinal))
                {
                    problems.Add(new ReadmeProblem(
                        LineAt(text, badge.Index),
                        $"плашка {dependency}: версия {version}, последний тег main — {expectedVersion}"));
                }
            }
        }

        var withoutBadges = BadgePattern.Replace(text, match => Blank(match.Value));
        if (!HasLink(withoutBadges, dependencyUrl))
            problems.Add(new ReadmeProblem(null, $"нет текстовой ссылки на {dependencyUrl} вне плашки"));

        return problems;
    }

    public static IReadOnlyList<ReadmeProblem> CheckDependency(
        string text,
        string consumer,
        string consumerUrl,
        bool russian)
    {
        var problems = new List<ReadmeProblem>();

        var phrase = russian ? UsedByRussian : UsedByEnglish;
        if (!text.Split('\n').Any(line => phrase.IsMatch(line) && HasLink(line, consumerUrl)))
        {
            var expected = russian ? "«Используется в …»" : "«Used by …»";
            problems.Add(new ReadmeProblem(null, $"нет строки {expected} со ссылкой на {consumer} ({consumerUrl})"));
        }

        foreach (var badge in BadgePattern.Matches(text).Where(match => PointsTo(match.Groups["link"].Value, consumerUrl)))
        {
            problems.Add(new ReadmeProblem(
                LineAt(text, badge.Index),
                $"плашка {consumer}: у зависимости плашки потребителя не должно быть — только текстовая ссылка"));
        }

        return problems;
    }

    static string? ParseBadgeVersion(string imageUrl, string dependency)
    {
        var prefix = ShieldsBadgePrefix + dependency.Replace("-", "--", StringComparison.Ordinal) + "-";
        if (!imageUrl.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var rest = imageUrl[prefix.Length..];
        var colorIndex = rest.LastIndexOf('-');
        if (colorIndex <= 0)
            return null;

        var version = rest[..colorIndex].Replace("--", "-", StringComparison.Ordinal);
        return version.Length == 0 ? null : version;
    }

    static bool HasLink(string text, string repositoryUrl)
        => LinkPattern.Matches(text).Any(match => PointsTo(match.Groups["url"].Value, repositoryUrl));

    static bool PointsTo(string url, string repositoryUrl)
    {
        var value = url.Trim().Trim('<', '>');
        if (!value.StartsWith(repositoryUrl, StringComparison.OrdinalIgnoreCase))
            return false;

        return value.Length == repositoryUrl.Length
            || value[repositoryUrl.Length] is '/' or '#' or '?';
    }

    static int LineAt(string text, int index)
        => text[..index].Count(character => character == '\n') + 1;

    static string Blank(string value)
        => new(value.Select(character => character == '\n' ? '\n' : ' ').ToArray());
}
