namespace DotnetBuild.Features.Output;

/// <summary>Печать отобранных строк с ограничением по количеству и ссылкой на полный лог.</summary>
public static class CompactWriter
{
    /// <summary>Обрезает список по `maxLines`, добавляя строку о скрытом остатке.</summary>
    public static IReadOnlyList<string> Trim(IReadOnlyList<string> lines, int maxLines)
    {
        if (maxLines <= 0 || lines.Count <= maxLines)
            return lines;

        var trimmed = new List<string>(lines.Take(maxLines))
        {
            $"... +{lines.Count - maxLines} more line(s)",
        };
        return trimmed;
    }

    public static void Write(IReadOnlyList<string> lines, string header, string logFile, int maxLines)
    {
        Console.WriteLine(header);

        foreach (var line in Trim(lines, maxLines))
            Console.WriteLine(line);

        Console.WriteLine($"full log: {logFile}");
    }
}
