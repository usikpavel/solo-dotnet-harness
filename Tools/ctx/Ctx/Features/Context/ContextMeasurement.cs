namespace Ctx.Features.Context;

/// <summary>Группа файлов постоянного контекста: подпись, число файлов, суммарные байты.</summary>
public sealed record ContextSource(string Label, int Files, long Bytes);

/// <summary>Дубль строки: нормализованный текст и места, где он встречается (`файл:строка`).</summary>
public sealed record DuplicateLine(string Text, IReadOnlyList<string> Locations);

/// <summary>Все найденные дубли: сколько всего и ограниченный список примеров.</summary>
public sealed record DuplicateReport(int Total, IReadOnlyList<DuplicateLine> Examples);

/// <summary>Замер постоянного контекста агента в одном репозитории.</summary>
public sealed record ContextMeasurement(
    string Repo,
    double BytesPerToken,
    long BudgetBytes,
    ContextSource Agents,
    ContextSource Rules,
    ContextSource Skills,
    ContextSource Memory,
    DuplicateReport Duplicates)
{
    /// <summary>Ядро — то, что грузится в каждой сессии: правила агента, без skills.</summary>
    public long CoreBytes => Agents.Bytes + Rules.Bytes;

    /// <summary>Тела skills грузятся по триггеру; постоянная плата — только их `description`.</summary>
    public long OnDemandBytes => Skills.Bytes;

    /// <summary>Постоянный контекст вместе с индексом памяти — столько агент получает на старте сессии.</summary>
    public long TotalBytes => CoreBytes + Memory.Bytes;

    public bool WithinBudget => CoreBytes <= BudgetBytes;

    public int Tokens(long bytes) => (int)Math.Round(bytes / BytesPerToken);
}

/// <summary>Собирает замер: размеры файлов правил и дубли строк между ними.</summary>
public static class ContextMeasurementFactory
{
    public static ContextMeasurement Measure(string repo, double bytesPerToken, long budget, int maxDuplicates)
    {
        var agentFiles = Existing(repo, "AGENTS.md");
        var ruleFiles = DirectoryFiles(Path.Combine(repo, ".comate", "rules"), "*.mdr");
        var skillFiles = SkillFiles(Path.Combine(repo, "Skills"))
            .Concat(SkillFiles(Path.Combine(repo, ".comate", "skills")))
            .ToList();
        var memoryFiles = Existing(repo, "MEMORY.md");

        var duplicates = DuplicateFinder.Find(
            agentFiles.Concat(ruleFiles).Concat(skillFiles).Concat(memoryFiles).ToArray(),
            repo,
            maxDuplicates);

        return new ContextMeasurement(
            repo,
            bytesPerToken,
            budget,
            Source("AGENTS.md", agentFiles),
            Source("`.comate/rules/*.mdr`", ruleFiles),
            Source("`Skills/*/SKILL.md` + `.comate/skills/*/SKILL.md` (по требованию)", skillFiles),
            Source("MEMORY.md", memoryFiles),
            duplicates);
    }

    static ContextSource Source(string label, IReadOnlyList<string> files)
        => new(label, files.Count, files.Sum(file => new FileInfo(file).Length));

    static List<string> Existing(string repo, params string[] relativePaths)
        => relativePaths
            .Select(path => Path.Combine(repo, path))
            .Where(File.Exists)
            .ToList();

    static List<string> DirectoryFiles(string directory, string pattern)
        => Directory.Exists(directory)
            ? Directory.GetFiles(directory, pattern, SearchOption.TopDirectoryOnly).Order().ToList()
            : [];

    static List<string> SkillFiles(string skillsDirectory)
        => Directory.Exists(skillsDirectory)
            ? Directory.GetDirectories(skillsDirectory)
                .Select(directory => Path.Combine(directory, "SKILL.md"))
                .Where(File.Exists)
                .Order()
                .ToList()
            : [];
}
