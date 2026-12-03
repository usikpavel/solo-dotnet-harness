namespace Uml.Features.Diagrams;

/// <summary>
/// Собирает схемы по путям из командной строки: файл берётся как есть, каталог обходится рекурсивно.
/// Служебные каталоги (`bin`, `obj`, `.git`, `.out`) при обходе пропускаются.
/// </summary>
public sealed class DiagramFileCollector
{
    static readonly HashSet<string> SkippedDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "bin",
        "obj",
        ".git",
        ".vs",
        ".out",
        "node_modules",
        "TestResults",
    };

    static readonly string[] Extensions = [".puml", ".plantuml"];

    public IReadOnlyList<string> Collect(IReadOnlyList<string> paths)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var files = new List<string>();

        foreach (var path in paths)
        {
            var full = Path.GetFullPath(path);
            if (File.Exists(full))
            {
                EnsureDiagram(full);
                if (seen.Add(full))
                    files.Add(full);
                continue;
            }

            if (!Directory.Exists(full))
                throw new FileNotFoundException($"путь не найден: {path}");

            foreach (var file in Directory.EnumerateFiles(full, "*", SearchOption.AllDirectories))
            {
                if (!IsDiagram(file) || IsSkipped(full, file))
                    continue;

                if (seen.Add(file))
                    files.Add(file);
            }
        }

        if (files.Count == 0)
            throw new InvalidOperationException($"не найдено ни одной схемы .puml: {string.Join(", ", paths)}");

        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    static void EnsureDiagram(string path)
    {
        if (!IsDiagram(path))
            throw new InvalidOperationException(
                $"не схема PlantUML: {path} (ожидается расширение .puml или .plantuml)");
    }

    static bool IsDiagram(string path)
        => Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    static bool IsSkipped(string root, string file)
    {
        var relative = Path.GetRelativePath(root, file);
        return relative.Split(Path.DirectorySeparatorChar)
            .Any(segment => SkippedDirectories.Contains(segment));
    }
}
