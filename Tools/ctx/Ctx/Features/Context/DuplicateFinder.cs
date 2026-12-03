namespace Ctx.Features.Context;

/// <summary>
/// Ищет строки, которые повторяются в файлах постоянного контекста: одно правило, записанное дважды,
/// расходится при первой правке. Сравнение — по нормализованному тексту (пробелы схлопнуты).
/// Служебные строки (заголовки, таблицы, ограды кода) и короткие строки не считаются.
/// </summary>
public static class DuplicateFinder
{
    const int MinLength = 60;
    const int MaxTextInReport = 100;

    public static DuplicateReport Find(IReadOnlyList<string> files, string repo, int maxExamples)
    {
        var byText = new Dictionary<string, List<string>>(StringComparer.Ordinal);

        foreach (var file in files)
        {
            var relativePath = Path.GetRelativePath(repo, file).Replace('\\', '/');
            var lines = File.ReadAllLines(file);
            for (var index = 0; index < lines.Length; index++)
            {
                var normalized = Normalize(lines[index]);
                if (normalized is null)
                    continue;

                if (!byText.TryGetValue(normalized, out var locations))
                {
                    locations = [];
                    byText[normalized] = locations;
                }

                locations.Add($"{relativePath}:{index + 1}");
            }
        }

        var duplicates = byText
            .Where(pair => pair.Value.Count > 1)
            .Select(pair => new DuplicateLine(Shorten(pair.Key), pair.Value))
            .OrderByDescending(line => line.Locations.Count)
            .ToArray();

        return new DuplicateReport(duplicates.Length, duplicates.Take(maxExamples).ToArray());
    }

    /// <summary>Текст без служебных строк; null — строку не сравниваем.</summary>
    static string? Normalize(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length < MinLength)
            return null;
        if (trimmed.StartsWith('#') || trimmed.StartsWith('|') || trimmed.StartsWith("```"))
            return null;

        return string.Join(' ', trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
    }

    static string Shorten(string text)
        => text.Length <= MaxTextInReport ? text : text[..MaxTextInReport] + "…";
}
