namespace DotnetBuild.Features.Tests;

/// <summary>
/// Фильтр MTP из подстроки имени теста: `--treenode-filter` понимает путь
/// `/сборка/пространство имён/класс/тест`, а `|` — только альтернативы внутри одного сегмента
/// (`/A/B/C/(X|Y)`), не между путями. Поэтому подстрока ищется в последнем сегменте — имени теста.
/// VSTest-выражения (`~`, `=`, `!`) и `-Exclude` для MTP не переводятся — отказ понятной ошибкой.
/// </summary>
public static class TestingPlatformFilter
{
    public static string Build(string? filter)
    {
        var terms = Terms(filter).ToList();
        return terms.Count switch
        {
            0 => string.Empty,
            1 => $"/*/*/*/*{terms[0]}*",
            _ => $"/*/*/*/({string.Join('|', terms.Select(term => $"*{term}*"))})",
        };
    }

    /// <summary>Причина отказа, если фильтр нельзя выразить деревом тестов MTP; `null` — можно.</summary>
    public static string? Unsupported(string? filter, string? exclude)
    {
        if (!string.IsNullOrWhiteSpace(exclude))
            return "-Exclude не поддерживается для MTP/TUnit: дерево тестов фильтруется только положительным -Filter.";

        var expression = Terms(filter)
            .FirstOrDefault(term => term.Any(symbol => "~=!&|()/".Contains(symbol)));
        return expression is null
            ? null
            : $"-Filter «{expression}» — выражение VSTest; для MTP/TUnit передайте подстроку имени теста.";
    }

    static IEnumerable<string> Terms(string? value) =>
        (value ?? string.Empty).Split(',').Select(term => term.Trim()).Where(term => term.Length > 0);
}