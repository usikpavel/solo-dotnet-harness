namespace Check.Features.Run;

/// <summary>
/// Язык скриптов под `Tools/`: `.ps1`, `.psm1`, `.cmd` (кроме `run.cmd`), `.bat`, `.py`, `.sh` — ошибка.
/// Тест инструмента — TUnit-проект `<Имя>.Tests`, разовый скрипт — C#.
/// </summary>
public static class ScriptLanguageCheck
{
    const int MaxReported = 10;

    static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin", "obj", ".out", "TestResults", "Temp", "node_modules", ".git", "upstream",
    };

    static readonly HashSet<string> ForbiddenExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".ps1", ".psm1", ".bat", ".py", ".sh",
    };

    public static CheckOutcome Run(string repoRoot)
    {
        var toolsRoot = Path.Combine(repoRoot, "Tools");
        if (!Directory.Exists(toolsRoot))
            return new CheckOutcome("scripts", false, "Tools/ нет");

        var offenders = new List<string>();
        foreach (var file in Directory.EnumerateFiles(toolsRoot, "*", SearchOption.AllDirectories))
        {
            if (IsSkipped(toolsRoot, file))
                continue;

            var relative = Path.GetRelativePath(repoRoot, file).Replace('\\', '/');
            var extension = Path.GetExtension(file);
            var name = Path.GetFileName(file);

            if (extension.Equals(".cmd", StringComparison.OrdinalIgnoreCase))
            {
                if (!name.Equals("run.cmd", StringComparison.OrdinalIgnoreCase))
                    offenders.Add(relative);
                continue;
            }

            if (ForbiddenExtensions.Contains(extension))
                offenders.Add(relative);
        }

        if (offenders.Count == 0)
            return new CheckOutcome("scripts", false, "скрипты на C#");

        var shown = offenders.Order(StringComparer.Ordinal).Take(MaxReported).ToArray();
        var tail = offenders.Count > shown.Length ? $"; и ещё {offenders.Count - shown.Length}" : string.Empty;
        return new CheckOutcome("scripts", true,
            $"{string.Join(", ", shown)}{tail}: не C#. Тест — TUnit-проект <Имя>.Tests, разовый скрипт — C# в Temp/; "
            + ".ps1/.cmd — только разведка");
    }

    static bool IsSkipped(string toolsRoot, string file)
    {
        var relative = Path.GetRelativePath(toolsRoot, file);
        return relative.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
            .Any(segment => SkippedDirectories.Contains(segment));
    }
}
