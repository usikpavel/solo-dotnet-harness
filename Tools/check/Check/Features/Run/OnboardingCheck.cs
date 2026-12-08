using System.Text.RegularExpressions;

namespace Check.Features.Run;

/// <summary>
/// Проверка `onboarding.md`: пути инструментов и документов существуют, порты совпадают с
/// `.comate/mcp.json` и `.vscode/tasks.json`. Файл — контракт с копией харнесса; проверка ловит
/// расхождение до пользователя.
/// </summary>
public static class OnboardingCheck
{
    const string FileName = "onboarding.md";
    const int MaxReported = 10;

    static readonly Regex ToolPath = new(@"Tools[\\/][A-Za-z0-9_.-]+[\\/]run\.cmd", RegexOptions.IgnoreCase);
    static readonly Regex DocPath = new(@"`(Docs[^`]+?\.md)`", RegexOptions.IgnoreCase);
    static readonly Regex UiPort = new(@"ui --port (\d+)");
    static readonly Regex ProxyPort = new(@"--transport http --port (\d+)");
    static readonly Regex FirstPort = new(@"--first-port (\d+)");

    public static CheckOutcome Run(string repoRoot)
    {
        var file = Path.Combine(repoRoot, FileName);
        if (!File.Exists(file))
            return new CheckOutcome("onboarding", true, $"{FileName} не найден");

        var text = File.ReadAllText(file);
        var problems = new List<string>();

        foreach (var match in ToolPath.Matches(text).Cast<Match>())
        {
            var relative = match.Value.Replace('\\', '/');
            if (!File.Exists(Path.Combine(repoRoot, relative)))
                problems.Add($"нет {relative}");
        }

        foreach (var match in DocPath.Matches(text).Cast<Match>())
        {
            var relative = match.Groups[1].Value.Trim().Replace('\\', '/');
            if (relative.Contains('<') || relative.Contains('{'))
                continue;
            if (!File.Exists(Path.Combine(repoRoot, relative)))
                problems.Add($"нет {relative}");
        }

        problems.AddRange(PortProblems(repoRoot, text));

        if (problems.Count == 0)
            return new CheckOutcome("onboarding", false, "пути и порты совпадают");

        var shown = problems.Distinct(StringComparer.Ordinal).Take(MaxReported).ToArray();
        var tail = problems.Count > shown.Length ? $"; и ещё {problems.Count - shown.Length}" : string.Empty;
        return new CheckOutcome("onboarding", true, string.Join("; ", shown) + tail);
    }

    static IEnumerable<string> PortProblems(string repoRoot, string text)
    {
        var ui = First(UiPort, text);
        var proxy = First(ProxyPort, text);
        var first = First(FirstPort, text);
        if (ui is null || proxy is null || first is null)
        {
            yield return "не найдены порты в onboarding.md";
            yield break;
        }

        if (!int.TryParse(ui, out var uiNumber)
            || !int.TryParse(proxy, out var proxyNumber)
            || !int.TryParse(first, out var firstNumber))
        {
            yield return "порты в onboarding.md не числа";
            yield break;
        }

        if (proxyNumber is < 9100 or > 9199)
            yield return $"порт прокси {proxy} вне диапазона 9100–9199";
        if (uiNumber == proxyNumber)
            yield return "порт просмотрщика задач совпадает с портом прокси";
        if (firstNumber != proxyNumber + 1)
            yield return $"--first-port {first} должен быть {proxyNumber + 1}";

        var mcp = Read(repoRoot, ".comate/mcp.json");
        if (mcp is null)
            yield return "нет .comate/mcp.json";
        else if (!mcp.Contains($"localhost:{proxy}/mcp", StringComparison.Ordinal))
            yield return $".comate/mcp.json: нет localhost:{proxy}/mcp";

        var tasks = Read(repoRoot, ".vscode/tasks.json");
        if (tasks is null)
            yield return "нет .vscode/tasks.json";
        else
        {
            foreach (var port in new[] { ui, proxy, first })
            {
                if (!tasks.Contains($"\"{port}\"", StringComparison.Ordinal))
                    yield return $".vscode/tasks.json: нет порта {port}";
            }
        }

    }

    static string? First(Regex regex, string text)
        => regex.Match(text) is { Success: true } match ? match.Groups[1].Value : null;

    static string? Read(string repoRoot, string relative)
    {
        var path = Path.Combine(repoRoot, relative.Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }
}
