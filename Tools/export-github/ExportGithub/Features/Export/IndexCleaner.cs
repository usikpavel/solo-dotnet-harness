namespace ExportGithub.Features.Export;

/// <summary>
/// Убирает из индексов (Docs/README.md, MEMORY.md) пункты, которые ссылаются на исключённые
/// документы, вместе с их продолжениями; опустевшие разделы `##` тоже уходят.
/// </summary>
public static class IndexCleaner
{
    public static void RemoveItems(string path, IReadOnlyList<string> markers)
    {
        if (!File.Exists(path))
            return;

        var lines = File.ReadAllLines(path).ToList();
        var kept = new List<string>(lines.Count);
        for (var i = 0; i < lines.Count; i++)
        {
            if (markers.Any(marker => lines[i].Contains(marker, StringComparison.OrdinalIgnoreCase)))
            {
                while (i + 1 < lines.Count && IsContinuation(lines[i + 1]))
                    i++;
                continue;
            }

            kept.Add(lines[i]);
        }

        RemoveEmptySections(kept);
        File.WriteAllLines(path, kept);
    }

    static bool IsContinuation(string line) => line.StartsWith(' ') || line.StartsWith('\t');

    static void RemoveEmptySections(List<string> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (!lines[i].StartsWith("## ", StringComparison.Ordinal))
                continue;

            var next = i + 1;
            while (next < lines.Count && string.IsNullOrWhiteSpace(lines[next]))
                next++;

            if (next >= lines.Count || lines[next].StartsWith("## ", StringComparison.Ordinal))
            {
                lines.RemoveRange(i, next - i);
                i--;
            }
        }
    }
}
