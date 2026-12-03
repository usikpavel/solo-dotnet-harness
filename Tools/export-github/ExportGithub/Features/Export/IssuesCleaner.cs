namespace ExportGithub.Features.Export;

/// <summary>Очереди Issues в экспорте пустые: маркер каталога и счётчик 0.</summary>
public static class IssuesCleaner
{
    const string CounterText = """
        # Счётчик задач

        Последний зарезервированный номер. Следующий номер — последняя числовая строка + 1.
        Файл ведёт `Tools/issues` (`counter reserve`); вручную не править.

        0
        """;

    public static void Clean(string repoRoot, IReadOnlyList<string> queues)
    {
        var issues = Path.Combine(repoRoot, "Issues");
        Directory.CreateDirectory(issues);

        foreach (var queue in queues)
        {
            var directory = Path.Combine(issues, queue);
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);

            Directory.CreateDirectory(directory);
            File.WriteAllText(Path.Combine(directory, ".gitkeep"), string.Empty);
        }

        File.WriteAllText(Path.Combine(issues, "COUNTER.md"), CounterText);
    }
}
