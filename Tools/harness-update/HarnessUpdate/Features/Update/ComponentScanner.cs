namespace HarnessUpdate.Features.Update;

/// <summary>
/// Собирает компоненты из снимка харнесса: инструменты, скиллы и правила.
/// Исключения проекта применяются здесь; отсутствующий компонент просто не попадает в набор.
/// </summary>
public static class ComponentScanner
{
    static readonly string[] IgnoredToolDirectories = ["bin", "obj", ".out", "TestResults", ".vs", ".serena"];

    public static (IReadOnlyList<Component> Components, IReadOnlyList<string> Excluded) Scan(
        string sourceRoot,
        ProjectConfig config)
    {
        var components = new List<Component>();
        var excluded = new List<string>();

        foreach (var directory in Directories(Path.Combine(sourceRoot, "Tools")))
        {
            var name = Path.GetFileName(directory);
            if (IgnoredToolDirectories.Contains(name, StringComparer.OrdinalIgnoreCase))
                continue;
            if (name != "Tools.Common" && !File.Exists(Path.Combine(directory, "run.cmd")))
                continue;
            if (config.ExcludeTools.Contains(name))
            {
                excluded.Add($"tool:{name}");
                continue;
            }

            components.Add(new Component(ComponentKind.Tool, name, new[] { $"Tools/{name}" }));
        }

        foreach (var directory in Directories(Path.Combine(sourceRoot, "Skills")))
        {
            var name = Path.GetFileName(directory);
            if (!File.Exists(Path.Combine(directory, "SKILL.md")))
                continue;
            if (config.ExcludeSkills.Contains(name))
            {
                excluded.Add($"skill:{name}");
                continue;
            }

            var paths = new List<string> { $"Skills/{name}" };
            if (Directory.Exists(Path.Combine(sourceRoot, ".comate", "skills", name)))
                paths.Add($".comate/skills/{name}");

            components.Add(new Component(ComponentKind.Skill, name, paths));
        }

        var rules = Path.Combine(sourceRoot, ".comate", "rules");
        if (Directory.Exists(rules))
        {
            foreach (var file in Directory.GetFiles(rules, "*.mdr").Order(StringComparer.OrdinalIgnoreCase))
            {
                var name = Path.GetFileName(file);
                var stem = Path.GetFileNameWithoutExtension(file);
                if (config.ExcludeRules.Contains(name) || config.ExcludeRules.Contains(stem))
                {
                    excluded.Add($"rule:{name}");
                    continue;
                }

                components.Add(new Component(ComponentKind.Rule, name, new[] { $".comate/rules/{name}" }));
            }
        }

        return (components, excluded);
    }

    static IEnumerable<string> Directories(string root)
        => Directory.Exists(root)
            ? Directory.GetDirectories(root).Order(StringComparer.OrdinalIgnoreCase)
            : [];
}
